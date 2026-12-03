CREATE TABLE dune_control.server_processes
(
    server_id UUID PRIMARY KEY,
    server_type SMALLINT NOT NULL CHECK (server_type IN (1, 2, 3)),
    region_id VARCHAR(64) NOT NULL,
    build_version VARCHAR(64) NOT NULL,
    capabilities TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
    max_players INTEGER NOT NULL CHECK (max_players BETWEEN 1 AND 1000),
    access_token_hash BYTEA NOT NULL CHECK (octet_length(access_token_hash) = 32),
    lifecycle_state SMALLINT NOT NULL CHECK (lifecycle_state BETWEEN 1 AND 10),
    health_status SMALLINT NOT NULL CHECK (health_status BETWEEN 1 AND 4),
    is_ready BOOLEAN NOT NULL DEFAULT FALSE,
    is_stale BOOLEAN NOT NULL DEFAULT FALSE,
    current_players INTEGER NOT NULL DEFAULT 0 CHECK (current_players >= 0 AND current_players <= max_players),
    registered_at_utc TIMESTAMPTZ NOT NULL,
    last_heartbeat_utc TIMESTAMPTZ NOT NULL
);

CREATE INDEX ix_server_processes_stale_heartbeat
    ON dune_control.server_processes (last_heartbeat_utc)
    WHERE is_stale = FALSE
      AND lifecycle_state NOT IN (6, 7, 8, 10);

CREATE INDEX ix_server_processes_routable
    ON dune_control.server_processes (region_id, server_type, registered_at_utc)
    WHERE lifecycle_state = 5
      AND health_status = 2
      AND is_ready = TRUE
      AND is_stale = FALSE;
