namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>上报只能补充已确认流水的场景信息。</summary>
public sealed record GamePlayerOrderPaymentReport(string OrderId, long PackageId, int? Level, string StrScene);
