using GameFrameX.Core.Middleware;

namespace GameFrameX.Client.Api.Services.PublicCallback;

public static class PaymentCallbackRoute
{
    public const string Template =
        $"~/{{{PublicCallbackRouteContext.ApplicationRouteKey}:long:min(1)}}/" +
        $"{{{PublicCallbackRouteContext.PackageRouteKey}:long:min(1)}}/[action]";
}
