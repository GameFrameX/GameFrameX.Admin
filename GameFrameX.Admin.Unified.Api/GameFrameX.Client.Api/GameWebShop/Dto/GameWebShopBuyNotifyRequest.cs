using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Client.Api.GameWebShop.Dto;

/// <summary>
/// 购买一个商品
/// </summary>
public sealed class GameWebShopBuyNotifyRequest
{
    [FromQuery(Name = "pid")]
    [Required(ErrorMessage = "")]
    public int Pid { get; set; }

    [FromQuery(Name = "trade_no")]
    [Required(ErrorMessage = "")]
    public string TradeNo { get; set; } = null!;

    [FromQuery(Name = "out_trade_no")]
    [Required(ErrorMessage = "")]
    public string OutTradeNo { get; set; } = null!;

    [FromQuery(Name = "type")]
    [Required(ErrorMessage = "")]
    public string Type { get; set; } = null!;

    [FromQuery(Name = "name")]
    [Required(ErrorMessage = "")]
    public string Name { get; set; } = null!;

    [FromQuery(Name = "money")]
    [Required(ErrorMessage = "")]
    public decimal Money { get; set; }

    [FromQuery(Name = "trade_status")]
    [Required(ErrorMessage = "")]
    public string TradeStatus { get; set; } = null!;

    [FromQuery(Name = "param")]
    [Required(ErrorMessage = "")]
    public string Param { get; set; } = null!; // 原始 param 字符串

    [FromQuery(Name = "sign")]
    [Required(ErrorMessage = "")]
    public string Sign { get; set; } = null!;

    [FromQuery(Name = "sign_type")]
    [Required(ErrorMessage = "")]
    public string SignType { get; set; } = null!;
}