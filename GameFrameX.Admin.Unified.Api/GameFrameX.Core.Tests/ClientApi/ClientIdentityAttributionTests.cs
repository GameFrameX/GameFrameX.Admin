using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientIdentityAttributionTests
{
    [Fact]
    public async Task Reactivation_RequiresProofOfTheSameGlobalIdentity()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedUser(41, "legacy", status: GameUserStatus.Deleted);
            var controller = Create(db);
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.ReActive(new GameUserReActiveRequest { Id = 41 }));
            Assert.Equal(GameUserStatus.Deleted, (await db.MainDb.Queryable<GameUserEntity>().FirstAsync(x => x.Id == 41)).Status);
        }
    }

    [Fact]
    public async Task Login_WithoutTrustedAttribution_DoesNotIssueSessionOrCreateProfile()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedUser(41, "legacy");
            var controller = Create(db);
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Login(new LoginGameUserEntityRequest { PackageId = 101, UserName = "legacy", Password = "password" }));
            Assert.Equal(0, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
            Assert.Equal(0, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Profile_FirstLoginCreatesOneRow_AndHistoricalDisabledApplicationCannotRevive()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedUser(41, "legacy");
            db.InitBusinessTables(typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity));
            db.SeedApplication(101, "identity-a");
            db.SeedApplication(202, "identity-b");
            var service = new ApplicationPlayerProfileService(db.MainDb);
            await service.EnsureAsync(101, 41);
            await service.EnsureAsync(202, 41);
            await service.EnsureAsync(202, 41);
            var first = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().FirstAsync(x => x.ApplicationId == 101);
            await db.MainDb.Updateable<GameAppPlayerProfileEntity>().SetColumns(x => new GameAppPlayerProfileEntity
            { IsDeleted = true, Status = (int)GameUserStatus.Banned, DeleteTime = 1234, DeletedId = 77, DeletedName = "operator" })
                .Where(x => x.Id == first.Id).ExecuteCommandAsync();
            await Assert.ThrowsAsync<BadHttpRequestException>(() => service.EnsureAsync(101, 41));
            await service.EnsureAsync(202, 41);
            var retained = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().FirstAsync(x => x.ApplicationId == 101);
            Assert.Equal(first.Id, retained.Id);
            Assert.Equal(1234, retained.DeleteTime);
            Assert.Equal(77, retained.DeletedId);
            Assert.Equal("operator", retained.DeletedName);
            Assert.Equal((int)GameUserStatus.Banned, retained.Status);
            Assert.True(retained.IsDeleted);
            Assert.Equal(2, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
            Assert.Equal(GameUserStatus.Active, (await db.MainDb.Queryable<GameUserEntity>().FirstAsync(x => x.Id == 41)).Status);
        }
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("not.a.jwt")]
    public async Task GlobalIdentityValidation_MalformedTokenDeniesInsteadOfThrowing(string token)
    {
        using (var db = new ClientApiTestDb())
        {
            var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("identity-test-policy", 60), db.MainDb);
            Assert.False((await issuer.ValidateAsync(token)).IsValid);
        }
    }

    [Fact]
    public async Task PublicKeys_ReturnOnlyVerifiedApplication_AndRejectUnattributedRequest()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(101, "ticket-a");
            db.SeedApplication(202, "ticket-b");
            db.InitBusinessTables(typeof(GameLoginTicketKeyEntity));
            await db.MainDb.Insertable(new[] {
                new GameLoginTicketKeyEntity { ApplicationId = 101, Kid = "ticket-a", Algorithm = "RS256", PublicKeyPem = "public-a", PrivateKeyPem = "private-a", IsEnabled = true },
                new GameLoginTicketKeyEntity { ApplicationId = 202, Kid = "ticket-b", Algorithm = "RS256", PublicKeyPem = "public-b", PrivateKeyPem = "private-b", IsEnabled = true }
            }).ExecuteCommandAsync();
            var context = new DefaultHttpContext();
            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = 101L;
            var accessor = new HttpContextAccessor { HttpContext = context };
            var resolver = new GameFrameX.Client.Api.Services.GameLoginTicket.GameLoginTicketKeyResolver(db.MainDb,
                FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60), accessor);
            var controller = new GameFrameX.Client.Api.GameLoginTicketKey.GameLoginTicketKeyController(resolver);
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.PublicKeys()));
            Assert.Equal("ticket-a", Assert.Single(data.EnumerateArray()).GetProperty("Kid").GetString());
            accessor.HttpContext = new DefaultHttpContext();
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.PublicKeys());
        }
    }

    [Fact]
    public async Task EmailVerification_CannotConsumeOtherApplicationsCode_OrSendWithoutAttribution()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(101, "mail-a");
            db.SeedApplication(202, "mail-b");
            db.SeedUser(41, "legacy");
            db.SeedEmailCode(51, "player@example.test", "123456", applicationId: 202);
            var context = new DefaultHttpContext();
            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = 101L;
            var sender = new GameFrameX.Client.Api.Services.Email.EmailSender(db.MainDb, new HttpContextAccessor { HttpContext = context });
            var controller = new GameFrameX.Client.Api.GameUserEmail.GameUserEmailController(db.Repository<GameUserEmailEntity>(), db.Repository<GameUserEntity>(), sender)
            { ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = context } };
            var input = new GameFrameX.Client.Api.GameUserEmail.Dto.GameUserMailVerifyEntityRequest { Email = "player@example.test", Code = "123456" };
            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.VerifyCode(input))));
            Assert.True((await db.MainDb.Queryable<GameUserEmailEntity>().InSingleAsync(51)).ExpirationTime > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = 202L;
            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.VerifyCode(input))));
            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.VerifyCode(input))));
            context.Items.Clear();
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.SendRegister(new GameFrameX.Client.Api.GameUserEmail.Dto.GameUserMailRegisterEntityRequest { Email = "player@example.test", Language = "zh" }));
        }
    }

    private static GameUserController Create(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEmailEntity), typeof(SessionKeyEntity), typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity));
        var controller = new GameUserController(db.Repository<GameUserEntity>(),
            new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("isolated-identity-tests", 60)),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(),
            new GameUserPasswordService());
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }
}
