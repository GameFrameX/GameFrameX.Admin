using GameFrameX.Client.Api.GameAccount.Dto;

namespace GameFrameX.Client.Api.GameAccount;

public partial class GameAccountController
{
    /// <summary>
    /// 绑定QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> BindQQ([FromBody] GameAccountBindQQRequest input)
    {
        return BindAsync(account => account.QqId == input.QQId, account => account.QqId = input.QQId,
            account => new { account.QqId }, AccountErrorCode.AccountQQIdByOtherUser);
    }

    /// <summary>
    /// 解绑QQ账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameAccountDetailResponse))]
    public Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindQQGameUser([FromBody] GameAccountUnbindQQRequest input)
    {
        return UnbindQQAsync(input.Password);
    }

    private Task<HttpJsonResultData<GameAccountDetailResponse>> UnbindQQAsync(string? password)
    {
        return UnbindAsync(account => account.QqId, account => account.QqId = null, AccountErrorCode.AccountNoBindQQ,
            password, account => account.EmailPassword ?? string.Empty);
    }
}
