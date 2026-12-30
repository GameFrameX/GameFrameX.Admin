namespace FulfillmentWireInterop;

/// <summary>目录中一个在售条目：金额与发放规格原文。</summary>
internal sealed record CatalogProduct(long AmountMinor, string GrantSpec);
