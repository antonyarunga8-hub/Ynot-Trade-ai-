-- Things that need attention. One row per event for the whole organization. Who has read it is kept per person.
CREATE TABLE alerts (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  org_id uuid NOT NULL, account_id uuid NOT NULL,
  severity text NOT NULL CHECK (severity IN ('Critical','Warning')),
  message text NOT NULL,
  dedupe_key text, -- the same key is stored once, so a lasting condition does not repeat itself
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id), UNIQUE (org_id, dedupe_key),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id)
);
CREATE TABLE alert_reads (
  org_id uuid NOT NULL, user_id uuid NOT NULL REFERENCES users, alert_id bigint NOT NULL,
  PRIMARY KEY (user_id, alert_id),
  FOREIGN KEY (org_id, alert_id) REFERENCES alerts (org_id, id)
);
DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['alerts','alert_reads'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY tenant ON %I USING (org_id = current_org()) WITH CHECK (org_id = current_org())', t);
  END LOOP;
END $$;
GRANT SELECT, INSERT ON alerts, alert_reads TO ynot_app;

ALTER TABLE bots ADD COLUMN problem_since timestamptz;

-- Accounts whose loss limits need watching: those with a position, and those that just traded and may now hold only cash.
CREATE INDEX ON executions (executed_at);
CREATE FUNCTION accounts_to_value() RETURNS TABLE (org_id uuid, account_id uuid)
  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
  AS $$ SELECT p.org_id, p.account_id FROM positions p WHERE p.quantity > 0
        UNION SELECT e.org_id, e.account_id FROM executions e WHERE e.executed_at > now() - interval '5 minutes' $$;
REVOKE ALL ON FUNCTION accounts_to_value() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION accounts_to_value() TO ynot_app;
