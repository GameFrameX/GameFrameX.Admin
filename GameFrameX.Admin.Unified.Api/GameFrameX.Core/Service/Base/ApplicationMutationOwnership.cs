using GameFrameX.Core.SqlSugar.OwnershipMigration;

namespace GameFrameX.Core.Service.Base;

/// <summary>写前复核与标准写动作描述共用实体的权威归属判据。</summary>
internal static class ApplicationMutationOwnership
{
    internal static bool IsDirect(Type entity) => OwnershipMigrationSchema.DirectEntityTypes.Contains(entity)
                                                    && !OwnershipMigrationSchema.AuditEntityTypes.Contains(entity);

    internal static bool IsSupported(Type entity) => IsDirect(entity) || ParentApplicationMutation.Supports(entity);
}
