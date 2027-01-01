namespace FulfillmentWireInterop;

/// <summary>GFX_GAME_WIRE_TARGET `app:area:env`。</summary>
internal sealed record WireTarget(long ApplicationId, long AreaId, bool IsSandbox)
{
    public static WireTarget Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new WireTarget(12001, 901, true);
        }

        var parts = text.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[0], out var applicationId) || !long.TryParse(parts[1], out var areaId)
            || parts[2] is not ("sandbox" or "release"))
        {
            throw new ScenarioFailure($"GFX_GAME_WIRE_TARGET must look like app:area:env (e.g. 12001:901:sandbox), got '{text}'");
        }

        return new WireTarget(applicationId, areaId, parts[2] == "sandbox");
    }
}