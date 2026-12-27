using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>仅在选择此约定的控制器上，为公开支付回调依次生成应用和分包正整数路径段。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PaymentCallbackConventionAttribute : Attribute, IControllerModelConvention
{
    private const string CallbackTemplate =
        $"~/{{{PublicCallbackRouteContext.ApplicationRouteKey}:long:min(1)}}/" +
        $"{{{PublicCallbackRouteContext.PackageRouteKey}:long:min(1)}}/[action]";

    public void Apply(ControllerModel controller)
    {
        foreach (var action in controller.Actions)
        {
            var callback = action.Attributes.OfType<PublicCallbackEndpointAttribute>().SingleOrDefault();
            if (callback?.CallbackKind != "payment")
            {
                continue;
            }

            foreach (var selector in action.Selectors)
            {
                selector.AttributeRouteModel = new AttributeRouteModel { Template = CallbackTemplate };
            }
        }
    }
}
