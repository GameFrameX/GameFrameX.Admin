using GameFrameX.Core.SqlSugar;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.PlayerCenter;

/// <summary>后台运营新增入口不得写入或枚举共享玩家身份；应用授权正反例由运营隔离 HTTP 测试覆盖。</summary>
public sealed class GameUserServiceAddTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreationWithoutApplicationAuthorization_RejectsBothEntryPoints_WithoutCreatingIdentity(bool byMail)
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(GameUserEntity));
            var service = new GameUserService(new SqlSugarRepository<GameUserEntity> { Context = db.MainDb });
            var request = new AddGameUserEntityByMailRequest
            {
                Email = "registration@example.invalid", EmailPassword = "mail-password", Password = "login-password",
                Name = "untrusted-registration", Status = GameUserStatus.Active
            };
            var failure = await Assert.ThrowsAsync<Exceptions.BusinessException>(async () =>
            {
                if (byMail)
                {
                    await service.AddByMailAsync(request);
                }
                else
                {
                    await service.AddAsync(request);
                }
            });
            Assert.Equal(20000001, failure.Code);
            Assert.False(await db.MainDb.Queryable<GameUserEntity>().AnyAsync());
        }
    }
}