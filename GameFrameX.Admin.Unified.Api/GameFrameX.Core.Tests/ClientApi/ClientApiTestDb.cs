using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.Cache;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.SignatureAuth;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Enum;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Foundation.Hash;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Base;
using GameFrameX.Entity.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Foundation.Json;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using GameFrameX.Core.Extension;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

internal sealed class ClientApiTestDb : IDisposable
{
    private readonly SqlSugar.PostgresTestDatabase? _postgres;
    private ApplicationEntity? _testApplication;

    public ClientApiTestDb() : this(CreateDatabase(), true)
    {
    }

    public static ClientApiTestDb CreatePostgres()
    {
        return new ClientApiTestDb();
    }

    private static SqlSugar.PostgresTestDatabase CreateDatabase()
    {
        if (!SqlSugar.PostgresTestDatabase.TryCreate(out var postgres, out var unavailable, "gfx_c108"))
        {
            throw new InvalidOperationException("PostgreSQL 测试库不可用：" + unavailable);
        }

        return postgres!;
    }

    internal ClientApiTestDb(SqlSugar.PostgresTestDatabase database, bool ownsDatabase = false)
    {
        _postgres = ownsDatabase ? database : null;
        try
        {
            var config = database.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            MainDb = SqlSugarClientConfig.AddSqlSugarClientService(config);
        }
        catch
        {
            _postgres?.Dispose();
            throw;
        }
    }

    /// <summary>当前主库是否为 PostgreSQL（受 <c>GFX_TEST_PG_CONNECTION_STRING</c> 控制）。</summary>
    public bool IsPostgres => MainDb.CurrentConnectionConfig.DbType == DbType.PostgreSQL;

    public SqlSugarScope MainDb { get; }

    public ReadServiceTestAuthorization AuthorizeAdmin(params string[] routes)
    {
        return new ReadServiceTestAuthorization(MainDb, TestApplication.Id, routes);
    }

    public ApplicationEntity TestApplication => _testApplication ??= SeedApplication(
        Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId(), "client-api-fixture");

    /// <summary>创建真实测试应用；多应用场景必须分别创建并显式传给根对象种子。</summary>
    public ApplicationEntity SeedApplication(long applicationId, string code)
    {
        InitBusinessTables(typeof(ApplicationEntity));
        var entity = new ApplicationEntity { Id = applicationId, Code = code, Name = code, IsEnabled = true, IsDeleted = false };
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    private long RequireApplication(long applicationId)
    {
        if (applicationId <= 0 || !MainDb.Queryable<ApplicationEntity>().Any(x => x.Id == applicationId))
        {
            throw new InvalidOperationException($"Seed application {applicationId} before its business objects.");
        }

        return applicationId;
    }

    private long AreaApplication(long areaId)
    {
        InitBusinessTables(typeof(GameAreaEntity));
        var area = MainDb.Queryable<GameAreaEntity>().Single(x => x.Id == areaId)
                   ?? throw new InvalidOperationException($"Seed real area {areaId} before its business objects.");
        return RequireApplication(area.ApplicationId);
    }


    public SqlSugarRepository<T> Repository<T>() where T : EntityBase, new()
    {
        return new SqlSugarRepository<T>(MainDb);
    }

    public ClientApiTestDb InitBusinessTables(params Type[] tableTypes)
    {
        MainDb.CodeFirst.InitTables(tableTypes);
        return this;
    }

    public DefaultHttpContext CreateHttpContext(long? packageId = null)
    {
        var context = new DefaultHttpContext();
        if (packageId.HasValue)
        {
            context.Items[PaymentOptionSettingProvider.PackageIdKey] = packageId.Value;
        }

        return context;
    }

    /// <summary>使用持久化密钥签名并通过真实中间件建立请求归属。</summary>
    public static void SignRequest(ISqlSugarClient database, HttpContext context, AppSignatureKeyEntity key)
    {
        context.Request.Method = "POST";
        var path = context.Request.Path.Value ?? "/";
        context.Request.Path = path;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = Interlocked.Increment(ref _signatureNonce).ToString();
        var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", key.Kid, timestamp, nonce, Array.Empty<byte>());
        var signature = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key.Secret), message));
        context.Request.Headers[SignatureValidationMiddleware.ColaSignatureHeader] = $"v2;{key.Kid};{timestamp};{nonce};{signature}";
        var middleware = new SignatureValidationMiddleware(_ => Task.CompletedTask);
        middleware.InvokeAsync(context, Options.Create(new SignatureValidationOptions { IsEnabled = true }),
            new MemoryCacheService(), new SignatureKeyResolver(database), NullLogger<SignatureValidationMiddleware>.Instance).GetAwaiter().GetResult();
        Assert.True(context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem));
    }

    private static long _signatureNonce;

    public void AttachContext(ControllerBase controller, long? packageId = null)
    {
        controller.ControllerContext = new ControllerContext { HttpContext = CreateHttpContext(packageId) };
    }

    public GameAppPackageEntity SeedPackage(long packageId, string packageName, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAppPackageEntity));
        // 幂等：同一测试库内重复播种同一分包不冲突，返回既有行。
        var existing = MainDb.Queryable<GameAppPackageEntity>().First(x => x.Id == packageId);
        if (existing != null)
        {
            return existing;
        }

        var entity = WithSelect(new GameAppPackageEntity
        {
            Id = packageId,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Name = "C108 Test Package",
            PackageName = packageName,
            PlatformCode = "ios",
            PlatformName = "iOS",
            ChannelCode = "official",
            ChannelName = "Official",
            IsEnabled = true,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAreaClassifyEntity SeedAreaClassify(long classifyId, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAreaClassifyEntity));
        var entity = WithSelect(new GameAreaClassifyEntity
        {
            Id = classifyId,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Name = "Asia",
            LocalizationKey = "area_asia",
            DockerRegister = "registry.test",
            ImageName = "game-server",
            DockerUserName = "user",
            DockerPassword = "password",
            ContainerNetName = "game-net",
            ContainerSubnet = "10.1.0.0/16",
            ContainerGateway = "10.1.0.1",
            IsEnabled = true,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAreaEntity SeedArea(long areaId, long classifyId, bool isEnabled = true, GameServerStatus status = GameServerStatus.Online)
    {
        InitBusinessTables(typeof(GameAreaEntity));
        var classify = MainDb.Queryable<GameAreaClassifyEntity>().Single(x => x.Id == classifyId)
                       ?? throw new InvalidOperationException($"Seed area classification {classifyId} first.");
        var entity = WithSelect(new GameAreaEntity
        {
            Id = areaId,
            ApplicationId = RequireApplication(classify.ApplicationId),
            Name = $"Area-{areaId}",
            ClassifyId = classifyId,
            IsEnabled = isEnabled,
            IsDeleted = false,
            ServerStatus = status,
            HttpManageUrl = "https://game.example.test",
            TcpSocketUrl = "tcp://game.example.test:7000",
            WebSocketUrl = "wss://game.example.test/ws",
            Capacity = 1000,
            CurrentLoad = 10,
            CreationTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            LastMaintenanceTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ServerVersion = "1.0.0",
            ServerType = "Normal",
            LocalizationKey = "area_test",
            Language = GameLanguage.ChineseSimplified,
            AllowedPlayerProfile = "all",
            ServerEvents = "none",
            AccessControls = "public",
            ServerContainerId = "container",
            ServerParams = "{}",
            AppVersion = "1.0.0"
        });
        entity.IsEnabled = isEnabled;
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAppFeatureSwitchEntity SeedFeatureSwitch(GameAppFeatureSwitchEntity entity)
    {
        InitBusinessTables(typeof(GameAppFeatureSwitchEntity));
        entity.ApplicationId = RequireApplication(entity.ApplicationId == 0 ? TestApplication.Id : entity.ApplicationId);
        WithBasic(entity);
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAppRemoteConfigEntity SeedRemoteConfig(long id, string packageName, string content, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAppRemoteConfigEntity));
        var entity = WithBasic(new GameAppRemoteConfigEntity
        {
            Id = id,
            Platform = "ios",
            ApplicationId = PackageApplication(packageName, applicationId),
            Package = packageName,
            AppVersion = "1.0.0",
            Language = "zh-CN",
            Channel = "official",
            CheckResourceUrl = "https://client.example.test/resource",
            CheckAppVersionUrl = "https://client.example.test/app",
            Content = content,
            AotCodeList = "[]",
            Priority = 10,
            RolloutPercent = 100,
            Description = "C108 global info"
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAppReleaseVersionEntity SeedAppVersion(long id, string packageName, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAppReleaseVersionEntity));
        var entity = WithBasic(new GameAppReleaseVersionEntity
        {
            Id = id,
            Platform = "ios",
            ApplicationId = PackageApplication(packageName, applicationId),
            Package = packageName,
            OldVersion = "1.0.0",
            AppVersion = "1.1.0",
            Language = "zh-CN",
            Channel = "official",
            DownloadUrl = "https://client.example.test/app.ipa",
            IsForce = true,
            Title = "Update",
            Announcement = "Upgrade now",
            Description = "C108 app version"
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAppAssetPackageVersionEntity SeedAssetPackageVersion(long id, string packageName, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAppAssetPackageVersionEntity), typeof(GameAppDeviceEntity));
        var entity = WithBasic(new GameAppAssetPackageVersionEntity
        {
            Id = id,
            Platform = "ios",
            ApplicationId = PackageApplication(packageName, applicationId),
            Package = packageName,
            AppVersion = "1.0.0",
            Language = "zh-CN",
            Channel = "official",
            AssetPackageName = "main",
            RootPath = "https://cdn.example.test/assets",
            ResourceVersion = "2026.07.18",
            Description = "C108 asset package"
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAnnouncementEntity SeedAnnouncement(long id, long? areaId, string language, string title, bool isActive = true, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameAnnouncementEntity));
        var entity = WithBasic(new GameAnnouncementEntity
        {
            Id = id,
            ApplicationId = areaId.HasValue ? AreaApplication(areaId.Value) : RequireApplication(applicationId ?? TestApplication.Id),
            AreaId = areaId,
            Language = language,
            Title = title,
            Content = $"{title} content",
            StartTime = DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeSeconds(),
            EndTime = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds(),
            Priority = 10,
            IsActive = isActive,
            IsEnabled = true,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameUserEntity SeedUser(
        long userId,
        string userName,
        string password = "password",
        GameUserStatus status = GameUserStatus.Active,
        string email = "",
        string deviceId = "")
    {
        InitBusinessTables(typeof(GameUserEntity));
        var entity = WithSelect(new GameUserEntity
        {
            Id = userId,
            Name = userName,
            UserName = userName,
            Password = PasswordHashHelper.Hash(PasswordHashAlgorithmKind.Argon2id, password),
            Email = email,
            EmailPassword = string.IsNullOrWhiteSpace(email) ? string.Empty : PasswordHashHelper.Hash(PasswordHashAlgorithmKind.Argon2id, password),
            Status = status,
            Phone = string.Empty,
            Avatar = string.Empty,
            GoogleId = string.Empty,
            AppleId = string.Empty,
            FacebookId = string.Empty,
            TwitterId = string.Empty,
            DiscordId = string.Empty,
            QqId = string.Empty,
            WeChatId = string.Empty,
            DeviceId = deviceId,
            IsEnabled = true,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GamePlayerEntity SeedPlayer(long playerId, long userId, long areaId, string name = "Player", bool isSandbox = false)
    {
        InitBusinessTables(typeof(GamePlayerEntity));
        AreaApplication(areaId);
        var entity = WithSelect(new GamePlayerEntity
        {
            Id = playerId,
            UserId = userId,
            AreaId = areaId,
            Name = name,
            Description = $"{name} description",
            Level = 1,
            IsSandbox = isSandbox,
            LastLoginTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            State = 0,
            Avatar = 0,
            CurrentExp = 0,
            CurrentLevelConfigId = 0,
            Gender = false,
            AvatarFrame = 0,
            AllRecharge = 0,
            OnlineTime = 0
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameGoodsEntity SeedGoods(long goodsId, long classifyId = 1, int configId = 10001, bool isEnabled = true, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameGoodsEntity));
        var entity = WithSelect(new GameGoodsEntity
        {
            Id = goodsId,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Name = $"Goods-{goodsId}",
            Description = "C108 goods",
            ClassifyId = classifyId,
            ConfigId = configId,
            Star = false,
            IsEnabled = isEnabled,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameWebShopEntity SeedWebShop(long shopId, string realPrice, string itemJson, bool isUp = true, int weight = 10, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameWebShopEntity));
        var entity = WithSelect(new GameWebShopEntity
        {
            Id = shopId,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Name = $"Shop-{shopId}",
            Logo = "https://client.example.test/logo.png",
            Description = "C108 webshop",
            KeyWords = "gift",
            Price = realPrice,
            RealPrice = realPrice,
            ItemJson = itemJson,
            IsUp = isUp,
            Sales = 0,
            Weight = weight
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GamePlayerOrderEntity SeedOrder(long orderId, long playerId, long areaId, string payChannel = "google", GamePlayerOrderStatusEnum status = GamePlayerOrderStatusEnum.Unpaid, decimal amount = 100m, string productId = "1", string? providerTransactionId = null, string? orderProviderId = null, bool isSandbox = false, long packageId = 6001)
    {
        InitBusinessTables(typeof(GamePlayerOrderEntity));
        // 奖励快照与建单方摘要同源计算，投递器只放行摘要一致的快照。
        var content = JsonHelper.Serialize(new GamePlayerOrderRewardSnapshot
        {
            PlayerId = playerId,
            ProductId = productId,
            Amount = (uint)amount,
            IsNeedPay = true,
            RewardsItem = new List<PropertyItemResponse>
            {
                new() { Id = 1, ItemId = 1, Count = 1 }
            }
        });
        var entity = WithBasic(new GamePlayerOrderEntity
        {
            Id = orderId,
            ApplicationId = AreaApplication(areaId),
            SourcePackageId = packageId,
            EffectivePackageId = packageId,
            Status = status,
            PlayerId = playerId.ToString(),
            Amount = (uint)amount,
            Content = content,
            GrantDigest = FulfillmentItems.CanonicalDigest(content),
            AreaId = areaId,
            OrderId = orderProviderId ?? $"provider-{orderId}",
            ProductId = productId,
            PayChannel = payChannel,
            Currency = payChannel == "xsolla" ? "USD" : "CNY",
            Channel = "channel",
            Platform = "ios",
            IsSandbox = isSandbox,
            AdventureSuffix = string.Empty,
            AccountId = $"account-{playerId}",
            PlayerRegisterTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            AppleTransactionId = string.Empty,
            AppleOriginalTransactionId = string.Empty,
            AppleReceiptEnvironment = string.Empty,
            AppleVerifiedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ProviderTransactionId = providerTransactionId ?? string.Empty
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameRedeemCodeEntity SeedRedeemCode(long codeId, string code, long areaId, string contents, bool isActive = true, int usageLimit = 1, int usedCount = 0, DateTime? startTime = null, DateTime? endTime = null, long? channelId = null, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameRedeemCodeEntity));
        var entity = WithBasic(new GameRedeemCodeEntity
        {
            Id = codeId,
            ApplicationId = areaId == 0 ? RequireApplication(applicationId ?? TestApplication.Id) : AreaApplication(areaId),
            AreaId = areaId,
            ChannelId = channelId,
            Code = code,
            Description = "C108 redeem code",
            IsActive = isActive,
            UsageLimit = usageLimit,
            UsedCount = usedCount,
            StartTime = startTime != null ? new DateTimeOffset(startTime.Value).ToUnixTimeSeconds() : DateTimeOffset.Now.AddHours(-1).ToUnixTimeSeconds(),
            EndTime = endTime != null ? new DateTimeOffset(endTime.Value).ToUnixTimeSeconds() : DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds(),
            Contents = contents
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameRedeemCodeChannelEntity SeedChannel(long channelId, string name, int playerUsageLimit = 0, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameRedeemCodeChannelEntity));
        var entity = WithSelect(new GameRedeemCodeChannelEntity
        {
            Id = channelId,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Name = name,
            PlayerUsageLimit = playerUsageLimit
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public SystemConfigEntity SeedSystemConfig(string code, string value, string name = "C108 system config")
    {
        MainDb.CodeFirst.InitTables(typeof(SystemConfigEntity));
        var entity = WithBasic(new SystemConfigEntity
        {
            Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Name = name,
            Code = code,
            Value = value,
            SysFlag = YesNoEnum.Y,
            GroupCode = "c108",
            OrderNo = 100,
            Remark = "C108 test config"
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameUserEmailEntity SeedEmailCode(long id, string email, string code, bool expired = false, long? applicationId = null)
    {
        InitBusinessTables(typeof(GameUserEmailEntity));
        var entity = WithBasic(new GameUserEmailEntity
        {
            Id = id,
            ApplicationId = RequireApplication(applicationId ?? TestApplication.Id),
            Email = email,
            UserName = email,
            Language = "zh-CN",
            TemplateId = "145225",
            Code = code,
            ExpirationTime = expired ? DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds() : DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
            IsEnabled = true,
            IsDeleted = false
        });
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public void Dispose()
    {
        MainDb.Dispose();
        _postgres?.Dispose();
    }

    private long PackageApplication(string packageName, long? applicationId)
    {
        InitBusinessTables(typeof(GameAppPackageEntity));
        var packages = MainDb.Queryable<GameAppPackageEntity>()
            .Where(x => x.PackageName == packageName)
            .WhereIF(applicationId.HasValue, x => x.ApplicationId == applicationId.Value)
            .ToList();
        if (packages.Count != 1)
        {
            throw new InvalidOperationException($"Seed exactly one package '{packageName}' before its configuration.");
        }

        return RequireApplication(packages[0].ApplicationId);
    }

    private T WithSelect<T>(T entity) where T : EntityBasicSelect
    {
        entity.Description ??= "C108 test data";
        return WithBasic(entity);
    }

    private T WithBasic<T>(T entity) where T : EntityBasic
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        entity.CreatedId = 1;
        entity.CreatedName = "c108";
        entity.CreatedTime = now;
        entity.UpdatedId = 1;
        entity.UpdatedName = "c108";
        entity.UpdateTime = now;
        entity.UpdateCount = 0;
        entity.DeletedId = 0;
        entity.DeletedName = string.Empty;
        entity.DeleteTime = 0;
        entity.RowVersion = 0;
        entity.IsDeleted = false;
        entity.IsEnabled = true;
        return entity;
    }
}