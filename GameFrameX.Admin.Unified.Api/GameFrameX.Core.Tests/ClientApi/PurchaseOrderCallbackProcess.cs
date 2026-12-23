using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>在独立 Client.Api 发布入口上验证回调路由、中间件、SQL 入账和后台投递。</summary>
internal static class PurchaseOrderCallbackProcess
{
    internal static async Task ConfirmAsync(PostgresTestDatabase database, GamePurchaseOrderEntity order, string privateKey, HttpClient http, bool stopAfterPayment = false)
    {
        var assembly = Environment.GetEnvironmentVariable("GFX_U2_ADMIN_HOST")!;
        using (var portProbe = new TcpListener(IPAddress.Loopback, 0))
        {
            portProbe.Start();
            var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            var origin = "http://127.0.0.1:" + port;
            var directory = Path.GetTempPath();
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = directory,
                RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(assembly);
            start.Environment["ASPNETCORE_URLS"] = origin;
            start.Environment["DBTYPE"] = "PostgreSQL";
            start.Environment["CONNECTIONSTRING"] = database.ConnectionString;
            start.Environment["SnowFlake__WorkerId"] = "6";
            start.Environment["OpenTelemetry__Endpoint"] = "";
            start.Environment["OpenTelemetry__ApiKey"] = "";
            const string target = "PurchaseOrderContract__FulfillmentTargets__0__";
            start.Environment[target + "ApplicationId"] = order.ApplicationId.ToString();
            start.Environment[target + "Environment"] = order.Environment;
            start.Environment[target + "AreaId"] = order.AreaId.ToString();
            start.Environment["PurchaseOrderContract__FulfillmentRetrySeconds__0"] = "1";
            start.Environment[target + "Kid"] = "local";
            start.Environment[target + "PrivateKeyPem"] = privateKey;
            using (var host = Process.Start(start)!)
            {
                host.BeginOutputReadLine();
                host.BeginErrorReadLine();
                try
                {
                    var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false, actualPrice: order.AmountMinor, transactionId: "wx-" + order.ProductId);
                    var url = origin + "/" + order.ApplicationId + "/7001/NotifyGoodsDelivery?timestamp=" + push.Timestamp + "&nonce=" + push.Nonce + "&signature=" + push.Signature;
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(65)))
                    {
                        while (true)
                        {
                            if (host.HasExited) { throw new InvalidOperationException("Client.Api exited with " + host.ExitCode); }
                            try
                            {
                                using (var body = new StringContent(push.Body, Encoding.UTF8, "application/json"))
                                {
                                    using (var response = await http.PostAsync(url, body, timeout.Token))
                                    {
                                        response.EnsureSuccessStatusCode();
                                        using (var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                                        {
                                            if (stopAfterPayment)
                                            {
                                                Assert.Equal(99999, result.RootElement.GetProperty("ErrCode").GetInt32());
                                                return;
                                            }
                                            if (result.RootElement.GetProperty("ErrCode").GetInt32() == 0) { return; }
                                        }
                                    }
                                }
                            }
                            catch (HttpRequestException exception) when (exception.StatusCode == null)
                            {
                                // Kestrel may still be initializing its package mapping.
                            }
                            await Task.Delay(250, timeout.Token);
                        }
                    }
                }
                finally
                {
                    if (!host.HasExited) { host.Kill(true); }
                    await host.WaitForExitAsync();
                }
            }
        }
    }
}
