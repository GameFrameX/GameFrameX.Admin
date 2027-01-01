#!/usr/bin/env bash
set -euo pipefail
exec "$(dirname "$0")/test-postgresql.sh" --filter 'FullyQualifiedName~ApplicationReferencesTests|FullyQualifiedName~UnifiedAudit_ExcludesGlobalUnknownForeignAndUnauthorizedSources|FullyQualifiedName~RecipientPreview_RejectsForeignAndUnknownAssociationsBeforeRemoteRead' \
    --logger 'trx;LogFileName=C424-catalog.trx'
