using GameFrameX.Foundation.Json;
using System.Text.Json;

namespace GameFrameX.Hub.Api.Dto.WebHook;

/// <summary>
/// Tapd WebHook 请求过来的数据模型
/// </summary>
public sealed class TapdWebHookData
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static TapdWebHookData? Parse(string json) => JsonSerializer.Deserialize<TapdWebHookData>(json, WireOptions);

    public sealed class WebHookDataEvent
    {
        public class WebHookDataEventObjectInfo
        {
            /// <summary>
            /// 创建人
            /// </summary>
            public string CurrentOwner { get; set; } = null!;

            /// <summary>
            /// 需求标题
            /// </summary>
            public string Name { get; set; } = null!;

            /// <summary>
            /// BUG标题
            /// </summary>
            public string Title { get; set; } = null!;
        }

        /// <summary>
        /// 事件数据
        /// </summary>
        public WebHookDataEventObjectInfo ObjectInfo { get; set; } = null!;

        /// <summary>
        /// 工作空间ID或项目ID
        /// </summary>
        public string WorkspaceId { get; set; } = null!;

        /// <summary>
        /// 用户名
        /// </summary>
        public string User { get; set; } = null!;

        /// <summary>
        /// 类型
        /// </summary>
        public string ObjectType { get; set; } = null!;

        /// <summary>
        /// ID
        /// </summary>
        public string Id { get; set; } = null!;

        /// <summary>
        /// 事件时间戳
        /// </summary>
        public int Timestamp { get; set; }

        /// <summary>
        /// 事件类型Key
        /// </summary>
        public string EventKey { get; set; } = null!;

        /// <summary>
        /// 来源
        /// </summary>
        public string From { get; set; } = null!;

        /// <summary>
        /// 事件ID
        /// </summary>
        public string EventId { get; set; } = null!;
    }

    /// <summary>
    /// 项目ID
    /// </summary>
    public string WorkspaceId { get; set; } = null!;

    /// <summary>
    /// 事件数据
    /// </summary>
    public WebHookDataEvent Event { get; set; } = null!;
}