using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Client.Api.Services.Email;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiUserEmailEndpointTests
{
    [Fact]
    public async Task SendRegister_UsesMainDatabaseWithoutLegacyContext_AndEnforcesInterval()
    {
        using (var database = new ClientApiTestDb())
        {
            database.InitBusinessTables(typeof(GameUserEmailEntity), typeof(GameUserEntity));
            var sender = new RecordingEmailSender();
            var controller = CreateController(database, nameof(GameAccountController.SendRegister));
            var request = new GameAccountEmailCodeRequest
            {
                Email = $"{Guid.NewGuid():N}@example.test", Language = "zh"
            };
            var first = ClientApiResultReader.Read(await controller.SendRegister(request, sender));
            var second = ClientApiResultReader.Read(await controller.SendRegister(request, sender));
            Assert.Equal(0, ClientApiResultReader.Code(first));
            Assert.NotEqual(0, ClientApiResultReader.Code(second));
            Assert.Equal(1, sender.SendCount);
            var record = await database.MainDb.Queryable<GameUserEmailEntity>().SingleAsync();
            Assert.Equal(request.Email, record.UserName);
            Assert.Equal(6, record.Code.Length);
            Assert.Equal(EmailPurpose.PlayerRegisterCode, sender.Purpose);
        }
    }

    [Fact]
    public async Task SendReset_UnknownAccountReturnsSuccessWithoutSending()
    {
        using (var database = new ClientApiTestDb())
        {
            database.InitBusinessTables(typeof(GameUserEmailEntity), typeof(GameUserEntity));
            var sender = new RecordingEmailSender();
            var controller = CreateController(database, nameof(GameAccountController.SendReset));
            var result = ClientApiResultReader.Read(await controller.SendReset(new GameAccountEmailCodeRequest
            {
                Email = $"{Guid.NewGuid():N}@example.test", Language = "en"
            }, sender));
            Assert.Equal(0, ClientApiResultReader.Code(result));
            Assert.Equal(0, sender.SendCount);
            Assert.Equal(0, await database.MainDb.Queryable<GameUserEmailEntity>().CountAsync());
        }
    }

    private static GameAccountController CreateController(ClientApiTestDb database, string action)
    {
        var controller = new GameAccountController(database.Repository<GameUserEntity>(),
            new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("email-tests", 60)),
            new ClientApiSessionKeyIssuer(database.Repository<SessionKeyEntity>()),
            database.Repository<GameUserEmailEntity>(), new GameUserPasswordService());
        ClientIdentityTestContext.Attach(database, controller, action);
        return controller;
    }

    internal sealed class RecordingEmailSender : IEmailSender
    {
        public int SendCount { get; private set; }
        public EmailPurpose Purpose { get; private set; }

        public Task<bool> SendTemplateAsync(EmailPurpose purpose, string receiverEmail, ulong templateId,
            string subject, IDictionary<string, string> templateData)
        {
            SendCount++;
            Purpose = purpose;
            return Task.FromResult(true);
        }

        public Task<string?> GetFromEmailAddressAsync()
        {
            return Task.FromResult<string?>(null);
        }

        public Task<EmailOptionsSnapshot?> GetSnapshotAsync(EmailPurpose purpose)
        {
            return Task.FromResult<EmailOptionsSnapshot?>(null);
        }
    }
}