using GameFrameX.Payment.Abstract;

namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>仅在当前请求中关联验签对象和不可变版本，不以候选顺序判定商户。</summary>
internal sealed class CallbackVersions
{
    internal Dictionary<IPaymentOptionSetting, GamePaymentConfigVersionEntity> Options { get; } = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<long> _verified = new();

    internal static T? Accept<T>(HttpContext context, IEnumerable<T> successful) where T : class, IPaymentOptionSetting
    {
        var matches = successful.ToList();

        if (context.Items[typeof(CallbackVersions)] is not CallbackVersions proof)
        {
            return matches.Count == 1 ? matches[0] : null;
        }

        proof._verified.Clear();
        if (matches.Count == 0 || matches.Any(m => !proof.Options.ContainsKey(m)))
        {
            return null;
        }

        var versions = matches.Select(m => proof.Options[m]).ToList();
        if (versions.Select(v => v.MerchantFingerprint).Distinct().Count() != 1)
        {
            LogHelper.Warning("支付回调命中多个商户，拒绝处理");
            return null;
        }

        foreach (var version in versions)
        {
            proof._verified.Add(version.Id);
        }

        return matches[0];
    }

    internal bool Matches(GamePlayerOrderEntity order)
    {
        return !order.IsDirectPurchase && order.PaymentConfigVersionId is long id && _verified.Contains(id) &&
               Options.Values.Any(v => v.Id == id && v.PackageId == order.EffectivePackageId && v.ApplicationId == order.ApplicationId &&
                                       v.PayChannel == order.PayChannel && v.IsSandbox == order.IsSandbox);
    }
}