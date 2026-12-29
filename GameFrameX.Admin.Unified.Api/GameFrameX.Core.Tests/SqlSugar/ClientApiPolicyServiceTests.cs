using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.ClientDelivery.ClientApiPolicy;
using GameFrameX.Application.ClientDelivery.ClientApiPolicy.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.ClientApiConfig;

namespace GameFrameX.Core.Tests.SqlSugar;

// + / 组合：合并表写路径语义。
// change：gfx-doc/dev/game-business/changes/-client-api-policy-merge/change.md
// AddAsync 空白 SigningKey → 服务端生成 64-hex；策略行作用域唯一；
// 票据固定到期时间 30 天上限；UpdateAsync <c>******</c> 与空白同义保留原值。
public sealed class ClientApiPolicyServiceTests : IDisposable
{
    private static bool EncryptionEnabled => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable));

    private readonly ClientApiTestDb _db = new();

    public ClientApiPolicyServiceTests()
    {
        _db.InitBusinessTables(typeof(ClientApiPolicyEntity));
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    private ClientApiPolicyService CreateService()
    {
        return new ClientApiPolicyService(
            new SqlSugarRepository<ClientApiPolicyEntity>(_db.MainDb),
            new GameFrameX.Core.Service.User.CurrentUserContext(new Microsoft.AspNetCore.Http.HttpContextAccessor()));
    }

    [Fact]
    public async Task AddAsync_BlankSigningKey_Generates64Hex()
    {
        using (var authorization = _db.AuthorizeAdmin("api/clientApiPolicy/add", "api/clientApiPolicy/update", "api/clientApiPolicy/detail"))
        {
            var service = CreateService();

            await authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest
            {
                SigningKey = string.Empty,
                LifetimeMinutes = 60,
                TicketExpireTime = 0,
            });

            var row = _db.MainDb.Queryable<ClientApiPolicyEntity>().Single();
            if (EncryptionEnabled)
            {
                Assert.True(SecretCrypto.IsEncrypted(row.SigningKey));
                var resolved = SecretCrypto.Decrypt(row.SigningKey)!;
                Assert.False(row.SigningKey.Contains(resolved, StringComparison.Ordinal));
                var validFormat = global::System.Text.RegularExpressions.Regex.IsMatch(resolved, "^[0-9a-f]{64}$");
                Assert.True(validFormat);
            }
            else
            {
                Assert.Matches("^[0-9a-f]{64}$", row.SigningKey);
            }
            var detail = await authorization.For("api/clientApiPolicy/detail", service).GetAsync(new BaseIdRequest { Id = row.Id });
            Assert.True(detail.SigningKey == SensitiveFieldMask.MaskValue);
        }
    }

    [Fact]
    public async Task AddAsync_DuplicateScope_ThrowsRecordAlreadyExists()
    {
        using (var authorization = _db.AuthorizeAdmin("api/clientApiPolicy/add", "api/clientApiPolicy/update"))
        {
            var service = CreateService();

            await authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest { SigningKey = "k1", });

            await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest { SigningKey = "k3", }));
        }
    }

    [Fact]
    public async Task AddAsync_TicketExpireBeyond30Days_ThrowsValidation()
    {
        using (var authorization = _db.AuthorizeAdmin("api/clientApiPolicy/add", "api/clientApiPolicy/update"))
        {
            var service = CreateService();

            await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest
            {
                SigningKey = "k1",
                TicketExpireTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 31L * 24 * 60 * 60,
            }));
        }
    }

    [Fact]
    public async Task UpdateAsync_MaskedSigningKey_PreservesStoredValue()
    {
        using (var authorization = _db.AuthorizeAdmin("api/clientApiPolicy/add", "api/clientApiPolicy/update", "api/clientApiPolicy/detail"))
        {
            var service = CreateService();
            var created = await authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest { SigningKey = "original-key", });
            Assert.True(created.SigningKey == SensitiveFieldMask.MaskValue);
            var original = _db.MainDb.Queryable<ClientApiPolicyEntity>().Single().SigningKey;

            var reads = 0;
            var table = _db.MainDb.EntityMaintenance.GetTableName<ClientApiPolicyEntity>();
            _db.MainDb.Aop.OnLogExecuting = (statement, _) =>
            {
                if (statement.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                    && statement.Contains(table, StringComparison.OrdinalIgnoreCase))
                {
                    reads++;
                }
            };
            try
            {
                await authorization.For("api/clientApiPolicy/update", service).UpdateAsync(new UpdateClientApiPolicyRequest
                {
                    Id = created.Id,
                    SigningKey = SensitiveFieldMask.MaskValue,
                    LifetimeMinutes = 90,
                    TicketExpireTime = 0,
                    RowVersion = 0,
                });
            }
            finally
            {
                _db.MainDb.Aop.OnLogExecuting = null;
            }
            // 原行读取一次，作用域唯一性检查一次。
            Assert.Equal(2, reads);

            var row = _db.MainDb.Queryable<ClientApiPolicyEntity>().Single();
            await AssertPreservedAsync(authorization, service, row, original);
            Assert.Equal(90, row.LifetimeMinutes);
        }
    }

    [Fact]
    public async Task UpdateAsync_BlankSigningKey_PreservesStoredValue()
    {
        using (var authorization = _db.AuthorizeAdmin("api/clientApiPolicy/add", "api/clientApiPolicy/update", "api/clientApiPolicy/detail"))
        {
            var service = CreateService();
            var created = await authorization.For("api/clientApiPolicy/add", service).AddAsync(new AddClientApiPolicyRequest { SigningKey = "original-key", });
            Assert.True(created.SigningKey == SensitiveFieldMask.MaskValue);
            var original = _db.MainDb.Queryable<ClientApiPolicyEntity>().Single().SigningKey;

            // 空白与掩码同义
            await authorization.For("api/clientApiPolicy/update", service).UpdateAsync(new UpdateClientApiPolicyRequest
            {
                Id = created.Id,
                SigningKey = string.Empty,
                LifetimeMinutes = 120,
                TicketExpireTime = 0,
                RowVersion = 0,
            });

            var row = _db.MainDb.Queryable<ClientApiPolicyEntity>().Single();
            await AssertPreservedAsync(authorization, service, row, original);
            Assert.Equal(120, row.LifetimeMinutes);
        }
    }

    private static async Task AssertPreservedAsync(ReadServiceTestAuthorization authorization,
        ClientApiPolicyService service, ClientApiPolicyEntity row, string original)
    {
        Assert.True(original == row.SigningKey);
        if (EncryptionEnabled)
        {
            Assert.True(SecretCrypto.IsEncrypted(row.SigningKey));
            Assert.False(row.SigningKey.Contains("original-key", StringComparison.Ordinal));
            Assert.True(SecretCrypto.Decrypt(row.SigningKey) == "original-key");
        }
        else
        {
            Assert.Equal("original-key", row.SigningKey);
        }
        var detail = await authorization.For("api/clientApiPolicy/detail", service).GetAsync(new BaseIdRequest { Id = row.Id });
        Assert.True(detail.SigningKey == SensitiveFieldMask.MaskValue);
    }
}
