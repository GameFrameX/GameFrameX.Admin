// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 支付回执验证结果中的商品项。
/// </summary>
/// <remarks>
/// A purchased item in the Xsolla payment receipt verification result.
/// </remarks>
public class XsollaVerifyReceiptItem
{
    /// <summary>
    /// Xsolla 回执商品项的 sku（镜像外部渠道交易商品形态 purchase.items[].sku）。外部渠道字段 sku，仅边界映射。
    /// </summary>
    /// <remarks>
    /// Gets or sets the item sku (mirrors the external channel transaction item shape purchase.items[].sku). External channel field sku, boundary mapping only.
    /// </remarks>
    /// <value>外部渠道 sku / External channel sku</value>
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// 商品名称。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product name.
    /// </remarks>
    /// <value>商品名称 / Product name</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 商品数量。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product quantity.
    /// </remarks>
    /// <value>商品数量 / Product quantity</value>
    public int Quantity { get; set; }

    /// <summary>
    /// 商品价格。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product price.
    /// </remarks>
    /// <value>商品价格 / Product price</value>
    public decimal Price { get; set; }

    /// <summary>
    /// 价格货币。
    /// </summary>
    /// <remarks>
    /// Gets or sets the currency of the price.
    /// </remarks>
    /// <value>价格货币 / Price currency</value>
    public string Currency { get; set; } = string.Empty;
}