ALTER TABLE dune_control.server_processes
    ADD COLUMN stale_since_utc TIMESTAMPTZ NULL,
    ADD COLUMN last_recovered_at_utc TIMESTAMPTZ NULL;
