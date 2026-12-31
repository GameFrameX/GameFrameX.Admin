using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

namespace FulfillmentWireInterop;

/// <summary>9 步联调场景（gfx-doc C58 wire-harness.md）：对真实宿主与自检宿主同一套断言。</summary>
internal static class Scenario
{
    private const int PayloadMismatchCode = 4110;

    public static async Task<int> RunAsync(IWireHost host, WireTarget target, CatalogProduct gem2, Action<string> log)
    {
        var bodies = new WireBodies(target);
        string order1 = "PO-INTEROP-1", order2 = "PO-INTEROP-2", orderPass = "PO-INTEROP-3", order3 = "PO-INTEROP-4";
        string? receiptId1 = null;
        long? committedAt1 = null;

        var steps = new ScenarioStep[]
        {
            new("grant 100003", async () =>
            {
                var digest = WireBodies.EmptyItemsDigest;
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(request.IdempotencyKey, receipt!.IdempotencyKey, "IdempotencyKey echo");
                Check.Equal(order1, receipt.OrderId, "OrderId echo");
                Check.Equal(digest, receipt.GrantDigest, "GrantDigest echo");
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, digest), "Classify(Grant)");
                receiptId1 = receipt.ReceiptId;
                committedAt1 = receipt.CommittedAt;
                return $"receiptId={receipt.ReceiptId} committedAt={receipt.CommittedAt}";
            }),
            new("replay same key", async () =>
            {
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1");
                var response = await host.GrantAsync(request);
                var receipt = response.Receipt;
                Check.That(receipt != null, Describe("receipt", response));
                Check.Equal(receiptId1, receipt!.ReceiptId, "ReceiptId on replay");
                Check.Equal(committedAt1, receipt.CommittedAt, "CommittedAt on replay");
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                return $"same receiptId={receipt.ReceiptId}";
            }),
            new("grant with wrong digest", async () =>
            {
                var request = bodies.Grant(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-1", WireBodies.WrongDigest);
                var response = await host.GrantAsync(request);
                Check.That(response.TransportSucceeded, Describe("transport", response));
                Check.Equal((int?)PayloadMismatchCode, response.BusinessCode, "BusinessCode");
                Check.Equal("payload-mismatch", response.Message, "Message");
                Check.That(response.Receipt == null, "Receipt must be null on business failure");
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                return $"code={response.BusinessCode} message={response.Message}";
            }),
            new("query", async () =>
            {
                var request = bodies.Query(order1);
                var response = await host.QueryAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Query, request.GrantDigest), "Classify(Query)");
                var wrong = bodies.Query(order1, WireBodies.WrongDigest);
                var mismatch = await host.QueryAsync(wrong);
                Check.That(mismatch.TransportSucceeded, Describe("transport", mismatch));
                Check.Equal((int?)PayloadMismatchCode, mismatch.BusinessCode, "BusinessCode");
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(mismatch, wrong.IdempotencyKey, order1, FulfillmentOperation.Query, wrong.GrantDigest), "Classify(Query)");
                return $"granted/final; wrong digest code={mismatch.BusinessCode}";
            }),
            new("grant 100004 from catalog", async () =>
            {
                var request = bodies.Grant(order2, 100004, gem2.AmountMinor, gem2.GrantSpec, "interop-2");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && receipt.Granted && receipt.Final, Describe("granted/final receipt", response));
                Check.Equal(FulfillmentVerdict.Settle, WireBodies.Classify(response, request.IdempotencyKey, order2, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                foreach (var orderId in new[] { order1, order2 })
                {
                    var state = await host.FixtureStateAsync(orderId);
                    Check.Equal("granted", state["status"]?.GetValue<string>(), $"fixture status {orderId}");
                    var entries = state["entries"] as JsonArray;
                    Check.That(entries != null, $"fixture entries {orderId}");
                    var currency = entries!.Where(entry => entry?["productType"]?.GetValue<string>() == "currency").ToList();
                    Check.Equal(1, entries!.Count, $"fixture entry count {orderId}");
                    Check.Equal(1, currency.Count, $"fixture currency entry count {orderId}");
                }

                return $"amount={gem2.AmountMinor} receiptId={receipt!.ReceiptId}";
            }),
            new("grant battlepass 100121", async () =>
            {
                var request = bodies.Grant(orderPass, 100121, 12800, WireBodies.BattlePassGrantSpec, "interop-3");
                var response = await host.GrantAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && !receipt.Granted && receipt.Final, Describe("final not-granted receipt", response));
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, orderPass, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                var state = await host.FixtureStateAsync(orderPass);
                Check.Equal("review", state["status"]?.GetValue<string>(), "fixture status");
                Check.Equal(0, (state["entries"] as JsonArray)?.Count ?? 0, "fixture entries");
                return $"receiptId={receipt!.ReceiptId} message={response.Message}";
            }),
            new("refund first order", async () =>
            {
                var request = bodies.Refund(order1, 100003, 600, WireBodies.GemCurrencyGrantSpec);
                var response = await host.RevokeAsync(request);
                var receipt = RequireTransport(response);
                Check.That(receipt != null && !receipt.Granted && receipt.Final, Describe("final not-granted receipt", response));
                Check.Equal(FulfillmentVerdict.Rejected, WireBodies.Classify(response, request.IdempotencyKey, order1, FulfillmentOperation.Revoke, request.GrantDigest), "Classify(Revoke)");
                var state = await host.FixtureStateAsync(order1);
                Check.Equal(1800000900L, state["refundRequestedAt"]?.GetValue<long>(), "fixture refundRequestedAt");
                return $"receiptId={receipt!.ReceiptId} message={response.Message}";
            }),
            new("wrong secret", async () =>
            {
                var request = bodies.Grant(order3, 100003, 600, WireBodies.GemCurrencyGrantSpec, "interop-4");
                var response = await host.GrantAsync(request, true);
                Check.That(response.Error?.StartsWith("transport:", StringComparison.Ordinal) == true, Describe("Error starting with transport:", response));
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(response, request.IdempotencyKey, order3, FulfillmentOperation.Grant, request.GrantDigest), "Classify(Grant)");
                var state = await host.FixtureStateAsync(order3);
                Check.Equal("missing", state["status"]?.GetValue<string>(), "fixture status");
                return $"error={response.Error}";
            }),
            new("query unknown key", async () =>
            {
                var request = bodies.Query("PO-INTEROP-NONE");
                var response = await host.QueryAsync(request);
                Check.That(response.TransportSucceeded, Describe("transport", response));
                Check.Equal((int?)0, response.BusinessCode, "BusinessCode");
                // 未落定：granted:false/final:false 回执或空回执都视为 Retry。
                Check.That(response.Receipt == null || !response.Receipt.Final, "Receipt must be absent or not final");
                Check.Equal(FulfillmentVerdict.Retry, WireBodies.Classify(response, request.IdempotencyKey, request.OrderId, FulfillmentOperation.Query, request.GrantDigest), "Classify(Query)");
                return response.Receipt == null ? "receipt=null" : "receipt not final";
            })
        };

        for (var index = 0; index < steps.Length; index++)
        {
            var number = index + 1;
            try
            {
                var detail = await steps[index].Run();
                log($"STEP {number} OK {steps[index].Name}: {detail}");
            }
            catch (ScenarioFailure failure)
            {
                log($"STEP {number} FAIL {failure.Message}");
                return 1;
            }
            catch (Exception exception) when (exception is not ScenarioFailure)
            {
                log($"STEP {number} FAIL {exception.GetType().Name}: {exception.Message}");
                return 1;
            }
        }

        log("INTEROP OK");
        return 0;
    }

    private static GamePlayerOrderDeliveryReceiptResponse? RequireTransport(FulfillmentResponse response)
    {
        Check.That(response.TransportSucceeded, Describe("transport success", response));
        return response.Receipt;
    }

    private static string Describe(string expectation, FulfillmentResponse response)
    {
        return $"expected {expectation}; got transport={response.TransportSucceeded} code={response.BusinessCode} message='{response.Message}' error='{response.Error}'" +
               (response.Receipt == null
                   ? " receipt=null"
                   : $" receipt(granted={response.Receipt.Granted} final={response.Receipt.Final} id={response.Receipt.ReceiptId} committedAt={response.Receipt.CommittedAt} key={response.Receipt.IdempotencyKey} order={response.Receipt.OrderId} digest={response.Receipt.GrantDigest})");
    }
}