using System.Security.Cryptography;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Core.Service.Business;

namespace GameFrameX.Core.Tests.ClientApi;

[Collection("MenuSeedCatalog")]
public sealed class GameLoginTicketSingleMainTests : IDisposable
{
    private readonly string? _originalKey = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);

    public GameLoginTicketSingleMainTests()
    {
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "ticket-single-main-test-secret");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, _originalKey);
    }

    // 「签发票据能用主库公钥验签」的原用例依赖已删除的 GameLoginTicketIssuer；GamePlayer 票据的同等断言在
    // GamePlayerSessionEndpointTests.Login_TicketCarriesSessionClaims_AndVerifiesWithPublishedMainDatabasePublicKey。
    [Fact]
    public async Task SigningAndPublishing_ShareLeaseAndAlgorithmFilters_AndPreserveExistingKid()
    {
        using (var database = new ClientApiTestDb())
        {
            using (var rsa = RSA.Create(2048))
            {
                database.InitBusinessTables(typeof(GameLoginTicketKeyEntity));
                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var entities = new[]
                {
                    new GameLoginTicketKeyEntity { Id = 1, Kid = "10-app-20-existing", IsEnabled = true },
                    new GameLoginTicketKeyEntity { Id = 2, Kid = "disabled", IsEnabled = false },
                    new GameLoginTicketKeyEntity { Id = 3, Kid = "expired", IsEnabled = true, ExpireTime = now - 1 },
                    new GameLoginTicketKeyEntity { Id = 4, Kid = "future", IsEnabled = true, NotBeforeTime = now + 300 },
                    new GameLoginTicketKeyEntity { Id = 5, Kid = "wrong-algorithm", IsEnabled = true }
                };
                foreach (var entity in entities)
                {
                    entity.ApplicationId = database.TestApplication.Id;
                    entity.Algorithm = entity.Id == 5 ? "HS256" : GameLoginTicketSigningKey.AlgorithmRs256;
                    entity.PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem();
                    entity.PublicKeyPem = rsa.ExportSubjectPublicKeyInfoPem();
                }

                await database.MainDb.Insertable(entities).ExecuteCommandAsync();
                var resolver = new GameLoginTicketKeyResolver(database.MainDb, FakeOptionsProvider.WithTicketPolicy(now + 60), ClientIdentityTestContext.Accessor(database));
                var signing = await resolver.ResolveSigningKeyAsync();
                var published = Assert.Single(await resolver.GetPublicKeysAsync());
                Assert.Equal("10-app-20-existing", signing.Kid);
                Assert.Equal(signing.Kid, published.Kid);
            }
        }
    }
}