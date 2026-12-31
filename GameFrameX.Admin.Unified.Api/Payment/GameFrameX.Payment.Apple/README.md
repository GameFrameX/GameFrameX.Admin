# GameFrameX Apple 支付模块

渠道名为 `apple`。客户端通过 StoreKit 2 获取交易号，向订单验真接口提交 `TransactionId`。请求包含旧字段 `ReceiptData` 时会被拒绝。

## 配置

在支付渠道管理中按分包和环境填写配置。不要把私钥写入仓库。

| 字段                            | 用途                            |
|-------------------------------|-------------------------------|
| `ApplePaymentBundleId`        | 应用标识                          |
| `ApplePaymentEnvironment`     | 沙盒 `sandbox` 或生产 `production` |
| `ApplePaymentPrivateKey`      | App Store Connect 的 .p8 私钥    |
| `ApplePaymentApiKeyId`        | 私钥对应的密钥编号                     |
| `ApplePaymentIssuerId`        | 签发方标识                         |
| `ApplePaymentRootCertificate` | 验证交易签名的根证书                    |
| `ApplePaymentUseServerApiV2`  | 默认开启，关闭后客户端验真入口拒绝请求           |

## 验真与发货

处理器通过 App Store Server API 查询交易并验证 JWS，检查交易号、应用标识、商品及环境。配置缺失、签名失败或内容不匹配时拒绝交易。支付确认服务核对实付金额和币种，事务内写入流水和发货意图。渠道交易号用于防止跨订单重复认领。

消费信息上报使用 `SendConsumptionInformation` 和 `ConsumptionRequest`。旧版上报方法及对应模型已移除。退款与通知仍通过原有渠道服务处理。

[Apple App Store Server API 文档](https://developer.apple.com/documentation/appstoreserverapi)
