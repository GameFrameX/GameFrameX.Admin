def legacy_order_export(web_root, application_id):
    """Install a migrated local export in the disposable host before the browser logs in."""
    folder = web_root / 'Upload' / 'LegacyExport'
    folder.mkdir(parents=True, exist_ok=True)
    name = '941500601.csv'
    (folder / name).write_bytes(b'order\r\nHistorical Business order B\r\n')
    return dict(id=941500601, application_id=application_id, file_scope='Application',
                source_module='gameOrder', provider='local', file_path='Upload/LegacyExport',
                file_name='historical-orders', suffix='.csv', url='/Upload/LegacyExport/' + name,
                storage_config_id=None, is_deleted=False)
