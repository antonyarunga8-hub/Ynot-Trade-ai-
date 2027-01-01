CREATE TABLE strategies (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  name text NOT NULL CHECK (length(name) BETWEEN 1 AND 60),
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id), UNIQUE (org_id, name)
);
-- A version never changes once saved, so a bot or report always refers to known rules.
CREATE TABLE strategy_versions (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL, strategy_id uuid NOT NULL,
  version int NOT NULL CHECK (version > 0),
  spec jsonb NOT NULL,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (strategy_id, version), UNIQUE (org_id, id),
  FOREIGN KEY (org_id, strategy_id) REFERENCES strategies (org_id, id)
);
-- Each bot owns one paper account, which gives it separate capital, limits and results.
CREATE TABLE bots (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  name text NOT NULL CHECK (length(name) BETWEEN 1 AND 50),
  account_id uuid NOT NULL UNIQUE,
  strategy_version_id uuid NOT NULL,
  symbol text NOT NULL,
  granularity int NOT NULL,
  allocation_pct numeric(5,2) NOT NULL CHECK (allocation_pct BETWEEN 1 AND 100),
  config_version int NOT NULL DEFAULT 1,
  status text NOT NULL DEFAULT 'Stopped' CHECK (status IN ('Stopped','Running','Paused')),
  note text NOT NULL DEFAULT '',
  started_by uuid REFERENCES users,
  last_bar timestamptz,
  last_heartbeat timestamptz,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  CHECK (status <> 'Running' OR started_by IS NOT NULL),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id),
  FOREIGN KEY (org_id, strategy_version_id) REFERENCES strategy_versions (org_id, id)
);
CREATE INDEX ON bots (status) WHERE status = 'Running';
CREATE TABLE bot_events (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  org_id uuid NOT NULL, bot_id uuid NOT NULL,
  kind text NOT NULL CHECK (kind IN ('Status','Order','Problem')),
  message text NOT NULL,
  bar timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, bot_id) REFERENCES bots (org_id, id)
);
CREATE INDEX ON bot_events (bot_id, id DESC);
ALTER TABLE orders ADD COLUMN bot_id uuid, ADD FOREIGN KEY (org_id, bot_id) REFERENCES bots (org_id, id);

DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['strategies','strategy_versions','bots','bot_events'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY tenant ON %I USING (org_id = current_org()) WITH CHECK (org_id = current_org())', t);
  END LOOP;
END $$;

CREATE FUNCTION running_bot_refs() RETURNS TABLE (org_id uuid, bot_id uuid)
  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
  AS $$ SELECT b.org_id, b.id FROM bots b WHERE b.status = 'Running' ORDER BY b.created_at $$;
REVOKE ALL ON FUNCTION running_bot_refs() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION running_bot_refs() TO ynot_app;
GRANT SELECT, INSERT, UPDATE ON bots TO ynot_app;
GRANT SELECT, INSERT ON strategies, strategy_versions, bot_events TO ynot_app;
