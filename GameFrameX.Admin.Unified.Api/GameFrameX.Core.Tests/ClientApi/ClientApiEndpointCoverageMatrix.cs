using System.Collections.ObjectModel;

namespace GameFrameX.Core.Tests.ClientApi;

internal static class ClientApiEndpointCoverageMatrix
{
    private static readonly ClientApiEndpointCoverage[] Endpoints =
    {
        Endpoint("GameAdWebHook.TopOnNotify", "GET", "api/GameAdWebHook/TopOnNotify/{packageId:long}", "ad-callback", false, false, false, true, "valid TopOn callback grants reward once", "invalid-route", "signature-failed", "duplicate-callback", "cross-package"),
        Endpoint("GameAdWebHook.PangleGlobalNotify", "GET", "api/GameAdWebHook/PangleGlobalNotify/{packageId:long}", "ad-callback", false, false, false, true, "valid Pangle callback grants reward once", "invalid-route", "signature-failed", "duplicate-callback", "cross-package"),
        Endpoint("GameAdWebHook.AdMobNotify", "GET", "api/GameAdWebHook/AdMobNotify/{packageId:long}", "ad-callback", false, false, false, true, "valid AdMob callback grants reward once", "invalid-route", "signature-failed", "duplicate-callback", "cross-package"),
        Endpoint("GameAdWebHook.UnityAdsNotify", "GET", "api/GameAdWebHook/UnityAdsNotify/{packageId:long}", "ad-callback", false, false, false, true, "valid UnityAds callback grants reward once", "invalid-route", "signature-failed", "duplicate-callback"),

        Endpoint("GameAnnouncement.List", "GET", "api/GameAnnouncementService/List", "announcement", true, true, false, false, "lists enabled announcements by language", "missing-context", "disabled-record-hidden"),
        Endpoint("GameAnnouncement.ListByAreaId", "POST", "api/GameAnnouncementService/ListByAreaId", "announcement", true, true, false, false, "lists enabled area announcements", "missing-context", "area-not-found"),

        Endpoint("GameAppVersion.GetInfo", "POST", "api/GameAppVersion/GetInfo", "client-config", true, true, false, false, "matches release version by app/package/platform/channel", "missing-package", "not-found", "disabled-record-hidden", "fallback-boundary"),
        Endpoint("GameArea.GetAreaList", "POST", "api/GameArea/GetAreaList", "area", true, true, false, false, "returns visible area tree", "missing-package", "closed-area-filter", "package-fallback"),
        Endpoint("GameAssetPackageVersion.GetInfo", "POST", "api/GameAssetPackageVersion/GetInfo", "client-config", true, true, false, false, "matches asset package version", "missing-package", "not-found", "disabled-record-hidden", "package-boundary"),
        Endpoint("GameAssetPackageVersion.RegisterDevice", "POST", "api/GameAssetPackageVersion/RegisterDevice", "client-config", true, true, false, false, "registers device idempotently by app and identifier", "missing-package", "empty-identifier"),
        Endpoint("GameFeatureSwitch.GetInfo", "POST", "api/GameFeatureSwitch/GetInfo", "client-config", true, true, false, false, "returns versioned feature switches with unchanged short-circuit", "missing-context", "missing-package", "audience-server-hidden", "out-of-window-hidden", "rollout-miss", "pascal-case"),
        Endpoint("GameRemoteConfig.GetInfo", "POST", "api/GameRemoteConfig/GetInfo", "client-config", true, true, false, false, "returns rollout-matched global info", "missing-package", "rollout-miss", "whitelist-boundary", "pascal-case"),
        Endpoint("GameLoginTicketKey.PublicKeys", "GET", "api/GameLoginTicketKey/PublicKeys", "ticket", true, true, false, false, "returns game public keys only", "missing-context", "missing-package", "private-key-not-returned"),

        Endpoint("GamePlayerOrder.NotifyAliPay", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyAliPay", "payment-callback", false, false, false, true, "valid AliPay notify ships once", "invalid-route", "signature-failed", "order-not-found", "amount-mismatch", "duplicate-callback"),
        Endpoint("GamePlayerOrder.NotifyApple", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyApple", "payment-callback", false, false, false, true, "valid Apple notification ships once", "invalid-route", "signature-failed", "order-not-found", "duplicate-callback", "refund-boundary"),
        Endpoint("GamePlayerOrder.NotifyGoogle", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyGoogle", "payment-callback", false, false, false, true, "valid Google Pub/Sub ships once", "invalid-route", "jwt-failed", "purchase-invalid", "order-not-found", "duplicate-callback"),
        Endpoint("GamePlayerOrder.NotifyWeChatPay", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyWeChatPay", "payment-callback", false, false, false, true, "valid WeChat Pay callback ships once", "invalid-route", "signature-failed", "amount-mismatch", "duplicate-callback"),
        Endpoint("GamePlayerOrder.NotifyXsolla", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyXsolla", "payment-callback", false, false, false, true, "valid Xsolla webhook ships once", "invalid-route", "signature-failed", "notification-unsupported", "order-not-found", "duplicate-callback"),
        Endpoint("GamePurchaseOrderWeChatMiniGame.Login", "POST", "api/GamePurchaseOrderWeChatMiniGame/Login", "purchase-order", true, true, false, false, "verifies the WeChat code and issues a scoped session", "unknown-identity", "disabled-channel"),
        Endpoint("GamePlayerOrder.NotifyGoodsDelivery", "GET", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyGoodsDelivery", "payment-callback", false, false, false, true, "echoes the verified WeChat registration challenge", "invalid-route", "wrong-signature"),
        Endpoint("GamePlayerOrder.NotifyGoodsDelivery", "POST", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyGoodsDelivery", "payment-callback", false, false, false, true, "records a verified Midas payment and acknowledges a settled receipt", "invalid-route", "wrong-payer", "wrong-signature", "duplicate"),
        Endpoint("GamePlayerOrder.Create", "POST", "api/GamePlayerOrder/Create", "purchase-order", true, true, false, false, "creates an application-signed order (machine entry: application key only, no player Bearer) after checking account and role ownership", "invalid-request", "invalid-signature", "session-signature-rejected", "bearer-only-rejected", "scope-mismatch", "not-configured", "offer-unavailable", "channel-unavailable"),
        Endpoint("GamePlayerOrder.QueryOrder", "POST", "api/GamePlayerOrder/QueryOrder", "purchase-order", true, true, true, false, "returns the exact three-state order snapshot without payment payload (machine entry: application or player-session signature plus player Bearer)", "protocol-mismatch", "bearer-required", "bearer-only-rejected", "order-not-found"),
        Endpoint("GamePlayerOrder.ListPendingOrders", "POST", "api/GamePlayerOrder/ListPendingOrders", "purchase-order", true, true, true, false, "pages in-flight orders from a server snapshot (machine entry: application or player-session signature plus player Bearer)", "protocol-mismatch", "bearer-required", "bearer-only-rejected", "invalid-request", "scope-mismatch", "not-configured", "invalid-cursor"),
        // 玩家订单会话入口（C474）：仅认玩家 Bearer，签名不能替代会话；与签名版三条互为独立端点，逐条登记。
        Endpoint("GamePlayerOrder.CreateWithSession", "POST", "api/GamePlayerOrder/CreateWithSession", "purchase-order", false, false, true, false, "creates an order under the player session (session entry: player Bearer only, no signature fallback)", "missing-bearer-401", "scope-mismatch", "not-configured", "offer-unavailable", "channel-unavailable"),
        Endpoint("GamePlayerOrder.QueryOrderWithSession", "POST", "api/GamePlayerOrder/QueryOrderWithSession", "purchase-order", false, false, true, false, "returns the exact three-state order snapshot under the player session (session entry: player Bearer only)", "missing-bearer-401", "cross-player-404"),
        Endpoint("GamePlayerOrder.ListPendingOrdersWithSession", "POST", "api/GamePlayerOrder/ListPendingOrdersWithSession", "purchase-order", false, false, true, false, "pages in-flight orders under the player session (session entry: player Bearer only)", "missing-bearer-401", "invalid-cursor"),

        Endpoint("GameRedeemCode.Consume", "POST", "api/GameRedeemCode/Consume", "redeem-code", true, true, false, false, "consumes active code once and sends item", "missing-package", "code-not-found", "not-active", "expired", "limit-exhausted", "already-used", "area-not-found"),

        // GamePlayer 会话体系（C475）：GamePlayerService 以最小 API 映射，身份只来自 /api/GameAccount/Login 的玩家 Bearer。
        Endpoint("GamePlayer.List", "POST", "api/GamePlayer/List", "player", false, false, true, false, "lists the caller's available role ids in the fixed area under the player session", "missing-bearer-401", "expired-token-401", "player-id-given-400", "area-offline-503", "all-roles-unavailable-409"),
        Endpoint("GamePlayer.Register", "POST", "api/GamePlayer/Register", "player", false, false, true, false, "returns the caller's existing role or registers one after the game server accepts the registration ticket", "missing-bearer-401", "player-id-given-400", "area-offline-503", "all-roles-unavailable-409", "game-server-rejected-409"),
        Endpoint("GamePlayer.Login", "POST", "api/GamePlayer/Login", "player", false, false, true, false, "issues a two-minute game_player_login ticket for an owned available role", "missing-bearer-401", "player-id-missing-400", "cross-user-player-403", "role-banned-403", "area-offline-503"),
        Endpoint("GamePlayer.Get", "POST", "api/GamePlayer/Get", "player", false, false, true, false, "returns details of the caller's available roles in the fixed area, or only the requested owned role", "missing-bearer-401", "expired-token-401", "cross-user-player-403", "player-id-non-positive-400", "disabled-or-deleted-role-403"),
        Endpoint("GamePlayer.ChangeName", "POST", "api/GamePlayer/ChangeName", "player", false, false, true, false, "renames an owned available role after the game server accepts req_player_change_name, then records the local name with row version", "missing-bearer-401", "game-server-rejected", "role-banned-403", "blank-name-400", "overlong-name-400", "cross-user-player-403", "version-conflict-409"),

        Endpoint("GameAccount.BindWeChat", "POST", "api/GameAccount/BindWeChat", "account", true, true, false, false, "binds WeChat account", "account-not-found", "already-bound-other-user"),
        Endpoint("GameAccount.UnbindWeChatGameUser", "POST", "api/GameAccount/UnbindWeChatGameUser", "account", true, true, false, false, "unbinds WeChat account", "account-not-found", "not-bound", "password-error"),
        Endpoint("GameAccount.BindQQ", "POST", "api/GameAccount/BindQQ", "account", true, true, false, false, "binds QQ account", "account-not-found", "already-bound-other-user"),
        Endpoint("GameAccount.UnbindQQGameUser", "POST", "api/GameAccount/UnbindQQGameUser", "account", true, true, false, false, "unbinds QQ account", "account-not-found", "not-bound", "password-error"),
        Endpoint("GameAccount.BindFacebook", "POST", "api/GameAccount/BindFacebook", "account", true, true, false, false, "binds Facebook account", "account-not-found", "already-bound-other-user"),
        Endpoint("GameAccount.UnbindFacebookGameUser", "POST", "api/GameAccount/UnbindFacebookGameUser", "account", true, true, false, false, "unbinds Facebook account", "account-not-found", "not-bound", "password-error"),
        Endpoint("GameAccount.EmailReset", "POST", "api/GameAccount/EmailReset", "account", true, true, false, false, "resets email password with valid code", "email-code-invalid", "account-not-found"),
        Endpoint("GameAccount.BindEmail", "POST", "api/GameAccount/BindEmail", "account", true, true, false, false, "binds email account", "account-not-found", "email-bound-other-user", "email-code-invalid"),
        Endpoint("GameAccount.BindPhone", "POST", "api/GameAccount/BindPhone", "account", true, true, false, false, "binds phone number", "invalid-access-token", "account-not-found", "phone-bound-other-user"),
        Endpoint("GameAccount.Login", "POST", "api/GameAccount/Login", "account", false, false, false, false, "verifies provider and returns AccessToken", "signature-required-for-password", "ambiguous-identifier", "invalid-credential", "channel-denied", "pascal-case"),
        Endpoint("GameAccount.RegisterByEmail", "POST", "api/GameAccount/RegisterByEmail", "account", true, true, false, false, "registers verified email and returns AccessToken", "invalid-code", "expired-code", "replayed-code", "wrong-application", "wrong-purpose", "account-exists", "pascal-case"),
        Endpoint("GameAccount.Register", "POST", "api/GameAccount/Register", "account", true, true, false, false, "registers guest account and returns AccessToken", "account-exists", "pascal-case"),
        Endpoint("GameAccount.Get", "POST", "api/GameAccount/Get", "account", true, true, true, false, "gets account by valid AccessToken subject", "invalid-access-token", "account-not-found", "cross-user-token"),
        Endpoint("GameAccount.BindAppleGameUser", "POST", "api/GameAccount/BindAppleGameUser", "account", true, true, false, false, "binds Apple account", "account-not-found", "apple-bound-other-user"),
        Endpoint("GameAccount.UnbindAppleGameUser", "POST", "api/GameAccount/UnbindAppleGameUser", "account", true, true, false, false, "unbinds Apple account", "account-not-found", "not-bound", "password-error"),
        Endpoint("GameAccount.BindGoogleGameUser", "POST", "api/GameAccount/BindGoogleGameUser", "account", true, true, false, false, "binds Google account", "account-not-found", "google-bound-other-user"),
        Endpoint("GameAccount.UnbindGoogleGameUser", "POST", "api/GameAccount/UnbindGoogleGameUser", "account", true, true, false, false, "unbinds Google account", "account-not-found", "not-bound", "password-error"),
        Endpoint("GameAccount.Unbind", "POST", "api/GameAccount/Unbind", "account", true, true, true, false, "unbinds provider from AccessToken subject", "invalid-access-token", "provider-not-bound", "cross-user-token"),
        Endpoint("GameAccount.LogOff", "POST", "api/GameAccount/LogOff", "account", true, true, true, false, "marks account deleting by AccessToken subject", "invalid-access-token", "account-not-found", "already-deleting"),
        Endpoint("GameAccount.ReActive", "POST", "api/GameAccount/ReActive", "account", true, true, false, false, "reactivates deleting account", "account-not-found", "not-deleting", "password-error"),

        Endpoint("GameUserArchive.Upload", "POST", "api/GameUserArchive/Upload", "archive", true, true, false, false, "upserts owned archive snapshot", "archive-sync-conflict"),
        Endpoint("GameUserArchive.Download", "POST", "api/GameUserArchive/Download", "archive", true, true, false, false, "downloads owned archive snapshot", "archive-not-found"),
        Endpoint("GameUserArchive.GetOtherProgress", "POST", "api/GameUserArchive/GetOtherProgress", "archive", true, true, false, false, "returns other players progress summary", "progress-not-found"),

        Endpoint("GameAccount.SendRegister", "POST", "api/GameAccount/SendRegister", "email-code", true, true, false, false, "sends register code through configured email", "missing-package", "rate-limited", "daily-limit", "email-missing"),
        Endpoint("GameAccount.VerifyCode", "POST", "api/GameAccount/VerifyCode", "email-code", true, true, false, false, "verifies active code", "code-not-found", "code-expired"),
        Endpoint("GameAccount.SendReset", "POST", "api/GameAccount/SendReset", "email-code", true, true, false, false, "sends reset code for existing account", "missing-package", "account-not-found", "rate-limited", "email-missing"),

        Endpoint("GameUserMisc.MarkLogout", "POST", "api/GameUserMisc/MarkLogout", "misc", true, true, false, false, "marks user logout state", "account-not-found"),
        Endpoint("GameUserMisc.RandomRobots", "POST", "api/GameUserMisc/RandomRobots", "misc", true, true, false, false, "returns random robot users excluding caller", "empty-robot-pool"),

        Endpoint("GamePlayerOrder.Verify", "POST", "api/GamePlayerOrder/Verify", "pay", true, true, true, false, "verify an existing receipt order once", "receipt-invalid", "transaction-bound-other-order", "duplicate-callback"),
        Endpoint("GamePlayerOrder.Report", "POST", "api/GamePlayerOrder/Report", "pay", true, true, true, false, "record reconciliation fields on an existing order", "order-not-found"),

        Endpoint("GameUserRace.Entry", "POST", "api/GameUserRace/Entry", "race", true, true, false, false, "enters user into race and returns entry state", "round-not-found", "already-joined"),

        Endpoint("GameUserRank.JoinRank", "POST", "api/GameUserRank/JoinRank", "rank", true, true, false, false, "joins rank group with entry tokens", "round-not-open", "already-joined"),
        Endpoint("GameUserRank.Query", "POST", "api/GameUserRank/Query", "rank", true, true, false, false, "queries rank board snapshot", "round-not-found"),
        Endpoint("GameUserRank.HeartBeat", "POST", "api/GameUserRank/HeartBeat", "rank", true, true, false, false, "refreshes rank heartbeat scores", "token-invalid"),

        Endpoint("GameUserReward.GetUserRewards", "POST", "api/GameUserReward/GetUserRewards", "reward", true, true, false, false, "lists user rewards by keys", "reward-key-not-found"),
        Endpoint("GameUserReward.ReceiveRewards", "POST", "api/GameUserReward/ReceiveRewards", "reward", true, true, false, false, "receives pending reward once", "reward-not-found", "already-received"),

        Endpoint("GameUserSession.Login", "POST", "api/GameUserSession/Login", "session", true, true, false, false, "establishes login session and returns heartbeat intervals", "client-version-blocked", "account-deleting", "account-not-found"),

        Endpoint("GameWebShop.Get", "POST", "api/GameWebShop/Get", "web-shop", true, true, false, false, "lists enabled webshop goods", "missing-context", "disabled-goods-hidden"),
        Endpoint("GameWebShop.Buy", "POST", "api/GameWebShop/Buy", "web-shop", true, true, false, false, "creates webshop buy request", "role-not-found", "area-not-found", "area-cannot-buy", "goods-not-found", "notify-url-context-missing"),
        Endpoint("GameWebShop.NotifyWebShop", "GET", "{appId:long:min(1)}/{packageId:long:min(1)}/NotifyWebShop", "web-shop-callback", false, false, false, true, "valid webshop notify sends mail once", "invalid-route", "signature-failed", "role-not-found", "goods-not-found", "duplicate-callback"),
    };

    public static IReadOnlyDictionary<string, ClientApiEndpointCoverage> ByKey { get; } =
        new ReadOnlyDictionary<string, ClientApiEndpointCoverage>(
            Endpoints.ToDictionary(endpoint => $"{endpoint.HttpMethod} {endpoint.Key}", StringComparer.Ordinal));

    private static ClientApiEndpointCoverage Endpoint(
        string key,
        string httpMethod,
        string route,
        string group,
        bool requires,
        bool requiresApp,
        bool requiresAccessToken,
        bool isPublicCallback,
        string successCase,
        params string[] failureCases)
    {
        return new ClientApiEndpointCoverage(
            key,
            httpMethod,
            route,
            group,
            requires,
            requiresApp,
            requiresAccessToken,
            isPublicCallback,
            successCase,
            failureCases);
    }
}
