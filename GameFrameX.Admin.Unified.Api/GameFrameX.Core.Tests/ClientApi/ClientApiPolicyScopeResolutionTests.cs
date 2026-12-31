using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Entity.Business.ClientApiConfig;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiPolicyScopeResolutionTests : IDisposable
{
    private readonly ClientApiTestDb _database = new();

    public ClientApiPolicyScopeResolutionTests()
    {
        _database.InitBusinessTables(typeof(ClientApiPolicyEntity));
    }

    [Fact]
    public async Task AllSections_UseLatestEnabledRowInVerifiedApplication()
    {
        var expireTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600;
        _database.MainDb.Insertable(new[]
        {
            new ClientApiPolicyEntity { Id = 1, ApplicationId = _database.TestApplication.Id, SigningKey = "old-key", IsEnabled = true },
            new ClientApiPolicyEntity
            {
                Id = 2, ApplicationId = _database.TestApplication.Id, SigningKey = "current-key", LifetimeMinutes = 60,
                TicketExpireTime = expireTime, EnableKeyAutoCreate = true, EnableSandBoxRecharge = true,
                EnableReturnHttpManager = true, IsEnabled = true
            },
            new ClientApiPolicyEntity { Id = 3, ApplicationId = _database.TestApplication.Id, SigningKey = "disabled-key", IsEnabled = false },
            new ClientApiPolicyEntity { Id = 999, ApplicationId = _database.SeedApplication(202, "policy-other").Id, SigningKey = "foreign", IsEnabled = true }
        }).ExecuteCommand();
        var provider = CreateProvider();

        Assert.Equal("current-key", (await provider.GetTokenPolicyAsync()).SigningKey);
        Assert.Equal(expireTime, (await provider.GetGameLoginTicketPolicyAsync()).TicketExpireTime);
        Assert.True((await provider.GetOrderPolicyAsync()).EnableSandBoxRecharge);
        Assert.True((await provider.GetAreaPolicyAsync()).EnableReturnHttpManager);
    }

    [Fact]
    public async Task DisabledRows_AreNotConsumed()
    {
        _database.MainDb.Insertable(new ClientApiPolicyEntity
        {
            Id = 1, ApplicationId = _database.TestApplication.Id, SigningKey = "disabled", IsEnabled = false, EnableSandBoxRecharge = true
        }).ExecuteCommand();
        var provider = CreateProvider();

        Assert.Null((await provider.GetTokenPolicyAsync()).SigningKey);
        Assert.False((await provider.GetOrderPolicyAsync()).EnableSandBoxRecharge);
    }

    [Fact]
    public async Task NoRows_ReturnsPlatformDefaults()
    {
        var provider = CreateProvider();
        var token = await provider.GetTokenPolicyAsync();
        Assert.Null(token.SigningKey);
        Assert.Equal(ClientApiPlatformDefaults.ClientApiTokenLifetimeMinutesDefault, token.LifetimeMinutes);
        Assert.False((await provider.GetOrderPolicyAsync()).EnableSandBoxRecharge);
        Assert.False((await provider.GetAreaPolicyAsync()).EnableReturnHttpManager);
    }

    [Fact]
    public async Task AllSections_ShareOneRequestSnapshot()
    {
        _database.MainDb.Insertable(new ClientApiPolicyEntity
        {
            Id = 1, ApplicationId = _database.TestApplication.Id, SigningKey = "cached-key", IsEnabled = true
        }).ExecuteCommand();
        var provider = CreateProvider();
        Assert.Equal("cached-key", (await provider.GetTokenPolicyAsync()).SigningKey);
        _database.MainDb.Insertable(new ClientApiPolicyEntity
        {
            Id = 2, ApplicationId = _database.TestApplication.Id, SigningKey = "new-key", IsEnabled = true, EnableSandBoxRecharge = true
        }).ExecuteCommand();

        Assert.False((await provider.GetOrderPolicyAsync()).EnableSandBoxRecharge);
        Assert.Equal("cached-key", (await provider.GetTokenPolicyAsync()).SigningKey);
        Assert.True((await CreateProvider().GetOrderPolicyAsync()).EnableSandBoxRecharge);
    }

    [Fact]
    public async Task MissingVerifiedApplication_RejectsPolicyInsteadOfSelectingAnyRow()
    {
        var provider = new ClientApiOptionsProvider(_database.MainDb, new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
        await Assert.ThrowsAsync<BadHttpRequestException>(() => provider.GetTokenPolicyAsync());
    }

    private ClientApiOptionsProvider CreateProvider()
    {
        return new ClientApiOptionsProvider(_database.MainDb, ClientIdentityTestContext.Accessor(_database));
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}