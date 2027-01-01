using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.GameLoginConfiguration.Dto;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Json;
using System.Text.Json;

namespace GameFrameX.Core.Service.GameLoginConfiguration;

/// <summary>应用登录策略与分包渠道授权。修改分包时仅更新登录字段。</summary>
public sealed class GameLoginConfigurationService : ITransientDependency
{
    private readonly SqlSugarRepository<ApplicationEntity> _applications;

    public GameLoginConfigurationService(SqlSugarRepository<ApplicationEntity> applications)
    {
        _applications = applications;
    }

    private ISqlSugarClient Database => _applications.Context;

    /// <summary>设置应用内所有分包共享的登录方式。</summary>
    public async Task UpdatePolicyAsync(GameLoginConfigurationPolicyUpdateRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Database, "api/GameLoginConfiguration/UpdatePolicy", input.ApplicationId);
        var enabled = ApplicationLoginSettings.Providers.Where(input.LoginProviders.Contains).ToArray();
        if (enabled.Length != input.LoginProviders.Length)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        var sources = string.Join(",", input.WeChatLoginSources.Distinct().OrderBy(value => value, StringComparer.Ordinal));
        var previousSources = string.Join(",", input.PreviousWeChatLoginSources);
        if (sources.Length > 2048 || input.WeChatLoginSources.Length > 100 ||
            input.WeChatLoginSources.Any(source => string.IsNullOrEmpty(source) || source.Contains(',')))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
        foreach (var source in input.WeChatLoginSources.Except(input.PreviousWeChatLoginSources))
        {
            if (!long.TryParse(source, out var id) || id <= 0 || id.ToString() != source ||
                !await ApplicationResourceQuery.EnabledPackages(Database, applicationId).AnyAsync(item => item.Id == id) ||
                !await Database.Queryable<GameFrameX.Entity.Business.Game.GamePaymentConfigEntity>()
                    .AnyAsync(item => item.ApplicationId == applicationId && item.PackageId == id && item.PayChannel == ApplicationLoginSettings.WeChatMiniGame &&
                                      item.IsEnabled == true && item.IsDeleted == false && item.CurrentVersionId > 0))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
        }

        var previous = string.Join(",", input.PreviousLoginProviders);
        var value = string.Join(",", enabled);
        var changed = await Database.Updateable<ApplicationEntity>()
            .SetColumns(item => new ApplicationEntity { LoginProviders = value, WeChatLoginSources = sources })
            .Where(item => item.WeChatLoginSources == previousSources || (item.WeChatLoginSources == null && previousSources == ""))
            .Where(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false &&
                           (item.LoginProviders == previous || (item.LoginProviders == null && previous == "")))
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
        }
    }

    public async Task<GameLoginConfigurationListResponse> ListAsync()
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Database, "api/GameLoginConfiguration/List");
        var application = await Database.Queryable<ApplicationEntity>().FirstAsync(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false);
        var packages = await ApplicationResourceQuery.EnabledPackages(Database, applicationId).OrderBy(item => item.Name).ToListAsync();
        var credentials = await Database.Queryable<GameFrameX.Entity.Business.Game.GamePaymentConfigEntity>()
            .Where(item => item.ApplicationId == applicationId && item.PayChannel == ApplicationLoginSettings.WeChatMiniGame &&
                           item.IsEnabled == true && item.IsDeleted == false && item.CurrentVersionId > 0)
            .Select(item => item.PackageId).ToListAsync();
        var result = new GameLoginConfigurationListResponse
        {
            LoginProviders = ApplicationLoginSettings.Read(application.LoginProviders),
            WeChatLoginSources = ApplicationLoginSettings.Read(application.WeChatLoginSources),
            Providers = LoginProviderCatalog.Providers.ToList()
        };
        foreach (var package in packages)
        {
            var snapshot = LoginConfigurationSnapshot.Read(package.LoginConfiguration);
            result.Packages.Add(new()
            {
                Id = package.Id, Name = package.Name, Channel = package.ChannelCode,
                Revision = snapshot.Revision, HasPaymentCredentials = credentials.Contains(package.Id)
            });
            foreach (var grant in ApplicationLoginSettings.Read(package.LoginGrants))
            {
                var parts = grant.Split(':');
                var definition = LoginProviderCatalog.Providers.FirstOrDefault(provider => provider.Name == parts[1]);
                if (definition == null)
                {
                    continue;
                }

                var entry = snapshot.Entries.GetValueOrDefault(grant);
                var row = new GameLoginConfigurationItemResponse
                {
                    PackageId = package.Id, Channel = parts[0], Provider = parts[1], Enabled = entry?.Enabled ?? true,
                    SourcePackageId = entry == null && definition.SupportsSharedCredentials ? package.WeChatLoginSourceId ?? 0 : entry?.SourcePackageId
                };
                foreach (var field in definition.Fields.Where(field => !field.Sensitive))
                {
                    if (entry != null && entry.Fields.TryGetValue(field.Key, out var value))
                    {
                        row.Fields[field.Key] = value;
                    }
                }
                result.Items.Add(row);
            }
        }
        return result;
    }

    public Task AddAsync(GameLoginConfigurationSaveRequest input)
    {
        return SaveAsync(input, true, false);
    }

    public Task UpdateAsync(GameLoginConfigurationSaveRequest input)
    {
        return SaveAsync(input, false, false);
    }

    public Task DeleteAsync(GameLoginConfigurationDeleteRequest input)
    {
        return SaveAsync(new()
        {
            ApplicationId = input.ApplicationId, PackageId = input.PackageId, Channel = input.Channel,
            Provider = input.Provider, Revision = input.Revision
        }, false, true);
    }

    private async Task SaveAsync(GameLoginConfigurationSaveRequest input, bool adding, bool deleting)
    {
        var route = deleting ? "api/GameLoginConfiguration/Delete" : adding ? "api/GameLoginConfiguration/Add" : "api/GameLoginConfiguration/Update";
        var applicationId = await ApplicationMutationGuard.RequireAsync(Database, route, input.ApplicationId);
        var package = await ApplicationResourceQuery.EnabledPackages(Database, applicationId).FirstAsync(item => item.Id == input.PackageId);
        var definition = LoginProviderCatalog.Providers.FirstOrDefault(item => item.Name == input.Provider);
        if (package == null || definition == null || input.Fields == null || !ApplicationLoginSettings.ValidName(input.Channel))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
        var snapshot = LoginConfigurationSnapshot.Read(package.LoginConfiguration);
        var key = $"{input.Channel}:{input.Provider}";
        var grants = ApplicationLoginSettings.Read(package.LoginGrants).ToList();
        if (snapshot.Revision != input.Revision || grants.Contains(key) == adding)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
        }
        var application = await Database.Queryable<ApplicationEntity>().FirstAsync(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false);
        if (deleting)
        {
            grants.Remove(key);
            snapshot.Entries.Remove(key);
        }
        else
        {
            if (adding)
            {
                grants.Add(key);
            }
            var previous = snapshot.Entries.GetValueOrDefault(key);
            if (input.Enabled && !ApplicationLoginSettings.Read(application.LoginProviders).Contains(input.Provider))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
            var entry = new LoginConfigurationEntry { Enabled = input.Enabled, SourcePackageId = input.SourcePackageId };
            if (input.SourcePackageId.HasValue)
            {
                // 零只保留历史本包/继承引用。新授权必须选应用明确开放的来源。
                var source = input.SourcePackageId.Value;
                var originalSource = previous == null ? package.WeChatLoginSourceId ?? 0 : previous.SourcePackageId;
                var allowed = source == 0
                    ? !adding && originalSource == 0
                    : ApplicationLoginSettings.Read(application.WeChatLoginSources).Contains(source.ToString());
                if (!definition.SupportsSharedCredentials || input.Fields.Count != 0 || !allowed)
                {
                    throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
                }
            }
            else
            {
                ValidateFields(definition, input, previous, entry);
            }
            snapshot.Entries[key] = entry;
        }
        var updated = string.Join(",", grants);
        ApplicationLoginSettings.ValidateGrants(updated, application.LoginProviders, package.LoginGrants);
        snapshot.Revision = Guid.NewGuid().ToString("N");
        var configuration = JsonHelper.Serialize(snapshot, JsonSerializerOptions.Default);
        var original = package.LoginConfiguration;
        var query = Database.Updateable<GameAppPackageEntity>()
            .SetColumns(item => new GameAppPackageEntity { LoginGrants = updated, LoginConfiguration = configuration })
            .Where(item => item.ApplicationId == applicationId && item.Id == input.PackageId && item.IsDeleted == false && item.IsEnabled == true);
        query = original == null ? query.Where(item => item.LoginConfiguration == null) : query.Where(item => item.LoginConfiguration == original);
        if (await query.ExecuteCommandAsync() != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
        }
    }

    private static void ValidateFields(GameLoginConfigurationProviderResponse definition, GameLoginConfigurationSaveRequest input,
        LoginConfigurationEntry? previous, LoginConfigurationEntry entry)
    {
        if (input.Fields.Keys.Any(key => !definition.Fields.Any(field => field.Key == key)))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
        foreach (var field in definition.Fields)
        {
            var value = input.Fields.GetValueOrDefault(field.Key);
            if (field.Sensitive && string.IsNullOrEmpty(value) && previous != null &&
                previous.Fields.TryGetValue(field.Key, out var retained) &&
                definition.Fields.Where(item => !item.Sensitive).All(item => previous.Fields.GetValueOrDefault(item.Key) == input.Fields.GetValueOrDefault(item.Key)))
            {
                entry.Fields[field.Key] = retained;
                continue;
            }
            if (string.IsNullOrWhiteSpace(value) || value.Length > 256 || value.Any(char.IsWhiteSpace) || SecretCrypto.IsEncrypted(value))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
            entry.Fields[field.Key] = field.Sensitive ? SecretCrypto.Encrypt(value)! : value;
        }
    }
}
