using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 履约协议的一对密钥：Admin 侧私钥 PEM 与下发给游戏服的公钥 PEM。
/// </summary>
/// <remarks>
/// A key pair of the fulfillment protocol: the Admin-side private PEM and the public PEM distributed to game servers.
/// </remarks>
public sealed record PurchaseOrderFulfillmentKeyPair(string PrivateKeyPem, string PublicKeyPem);
