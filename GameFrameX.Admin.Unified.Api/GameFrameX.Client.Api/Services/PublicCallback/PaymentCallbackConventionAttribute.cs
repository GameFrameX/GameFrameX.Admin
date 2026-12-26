using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>仅在选择此约定的控制器上，按声明顺序为公开支付回调生成正整数路径段。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PaymentCallbackConventionAttribute : Attribute, IControllerModelConvention
{
    private readonly string _template;

    public PaymentCallbackConventionAttribute(params string[] positiveLongParameters)
    {
        var segments = positiveLongParameters.Select(parameter => $"{{{parameter}:long:min(1)}}");
        _template = $"~/{string.Join('/', segments)}/[action]";
    }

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
                selector.AttributeRouteModel = new AttributeRouteModel { Template = _template };
            }
        }
    }
}
