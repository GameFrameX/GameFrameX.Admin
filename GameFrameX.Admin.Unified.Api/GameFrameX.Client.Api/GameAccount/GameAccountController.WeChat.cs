using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindWeChat([FromBody] GameAccountBindWeChatRequest input)
    {
        return BindAsync(account => account.WeChatId == input.WeChatId, account => account.WeChatId = input.WeChatId,
            account => new { account.WeChatId }, AccountErrorCode.AccountWeChatIdByOtherUser);
    }

    /// <summary>
    /// 解绑WeChat账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindWeChatGameUser([FromBody] GameAccountUnbindWeChatRequest input)
    {
        return UnbindWeChatAsync(input.Password);
    }

    private Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindWeChatAsync(string? password)
    {
        return UnbindAsync(account => account.WeChatId, account => account.WeChatId = null, AccountErrorCode.AccountNoBindWeChat,
            password, account => account.EmailPassword ?? string.Empty);
    }
}
