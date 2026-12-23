using System.Reflection;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.AliPay;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.PayConfig;

// /：支付配置读取链路解密收口——密文 ConfigJson（起库内形态）
// 经 PaymentOptionSettingProvider 反序列化前字段级解密，Option 拿到明文商户私钥。
// change：gfx-doc/dev/client-api/changes/-runtime-credential-decrypt-closure/change.md
// PG 真库回归：作用域 Where 的 Nullable.HasValue 闭包曾使 SqlSugar 生成非法 SQL
// （SQLite 报 near "IS"、PG 报 near "NOT"，真机冒烟发现 PG 同样失败），已提为局部布尔修复；
// 与公开回调测试同款 PG fixture。SQLite 侧等价回归见 RuntimeCredentialDecryptClosureTests。
public sealed class PaymentOptionSettingDecryptClosureTests
{
    [Fact]
    public void GetOptionSetting_SensitiveJsonFieldDecrypts()
    {
        var originalKey = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "unit-test-secret-key");
        _ = Assembly.Load("GameFrameX.Payment.AliPay");
        try
        {
            using (var fixture = new LegacyAdminTestDatabase())
            {
                fixture.InitBusinessTables(typeof(GameAppPackageEntity), typeof(GamePaymentConfigEntity));
                var package = fixture.Insert(new GameAppPackageEntity { ApplicationId = fixture.ApplicationId, PackageName = "pay.decrypt" });
                var configJson = PaymentConfigCrypto.EncryptConfigJson("alipay",
                    "{\"AliPayAppId\":\"2021001\",\"AliPayMerchantPrivateKey\":\"plain-merchant-key\",\"AliPayGatewayUrl\":\"https://openapi.alipay.com/gateway.do\"}");
                fixture.Insert(new GamePaymentConfigEntity
                {
                    ApplicationId = fixture.ApplicationId, PackageId = package.Id, Id = 1900000004201, IsEnabled = true, PayChannel = "alipay", ConfigJson = configJson,
                });

                var httpContext = new DefaultHttpContext();
                httpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = package.Id;
                var provider = new PaymentOptionSettingProvider(fixture.MainDb, new HttpContextAccessor { HttpContext = httpContext, });

                var setting = provider.GetOptionSetting<AliPayOptionSetting>("alipay");

                Assert.NotNull(setting);
                Assert.Equal("2021001", setting.AliPayAppId);
                Assert.Equal("2021001", setting.GetApplicationIdentifier());
                Assert.Equal("91F6A6F409AF55AEF392DB07E1CA830078DD5F3651FAC6A68BA8134636A6C85A",
                    GameFrameX.Core.Service.Business.PaymentVersions.Fingerprint("alipay",
                        PaymentConfigCrypto.DecryptConfigJson("alipay", configJson)));
                Assert.Equal("plain-merchant-key", setting.AliPayMerchantPrivateKey);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, originalKey);
        }
    }

}
