namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一条新旧对照差异：端点键、维度、旧值、新值与来源链。
/// </summary>
public sealed record AuthorizationCatalogDifference(string Key, string Dimension, string Previous, string Current, string Sources);
