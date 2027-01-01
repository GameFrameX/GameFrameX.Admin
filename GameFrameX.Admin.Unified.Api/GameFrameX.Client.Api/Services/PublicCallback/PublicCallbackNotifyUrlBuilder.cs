namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>只接收站点根地址或与本次应用、来源包完全匹配的回调地址。</summary>
public static class PublicCallbackNotifyUrlBuilder
{
    public static string? Build(string? url, string action, long applicationId, long? packageId)
    {
        if (applicationId <= 0 || packageId is not > 0 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            action is not ("NotifyAliPay" or "NotifyWeChatPay" or "NotifyWebShop"))
        {
            return null;
        }

        var path = FormattableString.Invariant($"/{applicationId}/{packageId}/{action}");
        return uri.AbsolutePath == "/" || uri.AbsolutePath == path ? uri.GetLeftPart(UriPartial.Authority) + path : null;
    }
}