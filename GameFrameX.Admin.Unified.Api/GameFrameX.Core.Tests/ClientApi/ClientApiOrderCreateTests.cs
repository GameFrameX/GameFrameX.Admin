using GameFrameX.Client.Api.Integrations.Payment;
using System.Text;
using System.Text.Json;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using GameFrameX.Client.Api.GameOrder;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiOrderCreateTests
{
    [Theory]
    [InlineData("missing")]
    [InlineData("tampered")]
    [InlineData("versionTampered")]
    [InlineData("session")]
    [InlineData("legacy")]
    [InlineData("deletedAccount")]
    [InlineData("foreignAccount")]
    [InlineData("foreignPackage")]
    [InlineData("valid")]
    public async Task Create_RequiresApplicationProofAndOwnershipEvenWhenEnforcementIsDisabled(string scenario)
    {
        using (var database = new ClientApiTestDb())
        {
            await PurchaseOrderTestContext.SeedAsync(database);
            var controller = PurchaseOrderTestContext.CreateController(database);
            var context = controller.HttpContext;
            context.Request.Headers.Remove("Authorization");
            var request = PurchaseOrderTestContext.Create(database.TestApplication.Id);
            if (scenario == "deletedAccount")
            {
                await database.MainDb.Updateable<GameUserEntity>().SetColumns(user => user.IsDeleted == true)
                    .Where(user => user.Id == PurchaseOrderTestContext.UserId).ExecuteCommandAsync();
            }
            if (scenario == "foreignAccount")
            {
                request.AccountId = "1002";
            }
            if (scenario == "foreignPackage")
            {
                request.PackageId = 999999;
            }

            JsonElement result;
            if (scenario is "session" or "legacy")
            {
                context.Items.Remove(ApplicationRuntimeResolver.VerifiedSignatureKeyItem);
                if (scenario == "session")
                {
                    context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] =
                        new VerifiedSignatureKey(1, request.AppId, "u2-session-test") { IsPlayerSession = true };
                }
                else
                {
                    context.Items[ApplicationRuntimeResolver.VerifiedLegacySignatureItem] = true;
                }
                result = ClientApiResultReader.Read(await controller.CreateOrder(request));
            }
            else
            {
                result = await SubmitSignedAsync(controller, database, request, scenario);
            }

            var orders = await database.MainDb.Queryable<GameOrderEntity>().ToListAsync();
            if (scenario == "valid")
            {
                Assert.Equal(0, ClientApiResultReader.Code(result));
                Assert.Equal(Assert.Single(orders).OrderId, ClientApiResultReader.Data(result).GetProperty("OrderId").GetString());
            }
            else
            {
                Assert.NotEqual(0, ClientApiResultReader.Code(result));
                Assert.Empty(orders);
            }
        }
    }

    private static async Task<JsonElement> SubmitSignedAsync(GameOrderController controller, ClientApiTestDb database,
        CreateOrderRequest request, string scenario)
    {
        var context = controller.HttpContext;
        context.Items.Remove(ApplicationRuntimeResolver.VerifiedSignatureKeyItem);
        Assert.True(string.IsNullOrEmpty(context.Request.Headers.Authorization));
        context.Request.Method = "POST";
        context.Request.Path = "/api/GameOrder/Create";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var keyIdentifier = "player-test-" + database.TestApplication.Id;
        var key = database.MainDb.Queryable<AppSignatureKeyEntity>().Single(row => row.Kid == keyIdentifier);
        var payload = JsonSerializer.SerializeToNode(request)!.AsObject();
        if (scenario == "versionTampered")
        {
            payload["ProtocolVersion"] = "2";
        }
        var message = CanonicalRequestBuilder.BuildV2Message("POST", context.Request.Path.Value!, "", key.Kid, timestamp, "1", JsonSerializer.SerializeToUtf8Bytes(payload));
        var signature = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key.Secret), message));
        if (scenario != "missing")
        {
            context.Request.Headers[SignatureValidationMiddleware.ColaSignatureHeader] = $"v2;{key.Kid};{timestamp};1;{signature}";
        }
        if (scenario == "tampered")
        {
            payload[nameof(request.ProductId)] = "tampered";
        }
        if (scenario == "versionTampered")
        {
            // 从已签原文删去旧字段后正文可以绑定，但不能沿用原签名。
            Assert.True(payload.Remove("ProtocolVersion"));
        }
        JsonElement response = default;
        var middleware = new SignatureValidationMiddleware(async current =>
        {
            var body = await JsonSerializer.DeserializeAsync<CreateOrderRequest>(current.Request.Body);
            response = ClientApiResultReader.Read(await controller.CreateOrder(body!));
        });
        using (var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(payload)))
        {
            context.Request.Body = stream;
            await middleware.InvokeAsync(context, Options.Create(new SignatureValidationOptions { IsEnabled = false }),
                new MemoryCacheService(), new SignatureKeyResolver(database.MainDb), NullLogger<SignatureValidationMiddleware>.Instance);
        }
        return response;
    }
}
