-- Tenant isolation: the API connects as a role that does not own these tables, so row-level security always
-- applies to it. Each transaction sets app.org_id (and app.user_id); without them, tenant tables return no rows.

CREATE FUNCTION current_org() RETURNS uuid LANGUAGE sql STABLE AS $$ SELECT nullif(current_setting('app.org_id', true), '')::uuid $$;
CREATE FUNCTION current_app_user() RETURNS uuid LANGUAGE sql STABLE AS $$ SELECT nullif(current_setting('app.user_id', true), '')::uuid $$;

CREATE TABLE users (
  id uuid PRIMARY KEY,
  email text NOT NULL UNIQUE CHECK (email = lower(email)),
  password_hash text NOT NULL,
  failed_logins int NOT NULL DEFAULT 0,
  locked_until timestamptz,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE organizations (
  id uuid PRIMARY KEY,
  name text NOT NULL CHECK (length(name) BETWEEN 1 AND 100),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE memberships (
  org_id uuid NOT NULL REFERENCES organizations,
  user_id uuid NOT NULL REFERENCES users,
  role text NOT NULL CHECK (role IN ('owner','admin','trader','analyst','viewer')),
  created_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (org_id, user_id)
);
CREATE INDEX ON memberships (user_id);
-- Only a SHA-256 of each session or invitation token is stored.
CREATE TABLE sessions (
  token_hash bytea PRIMARY KEY,
  user_id uuid NOT NULL REFERENCES users,
  org_id uuid NOT NULL REFERENCES organizations,
  expires_at timestamptz NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE invitations (
  token_hash bytea PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  email text NOT NULL CHECK (email = lower(email)),
  role text NOT NULL CHECK (role IN ('admin','trader','analyst','viewer')),
  expires_at timestamptz NOT NULL,
  accepted_at timestamptz,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE candles (
  source text NOT NULL,
  symbol text NOT NULL,
  granularity int NOT NULL,
  open_time timestamptz NOT NULL,
  open numeric(38,18) NOT NULL, high numeric(38,18) NOT NULL,
  low numeric(38,18) NOT NULL, close numeric(38,18) NOT NULL,
  volume numeric(38,18) NOT NULL,
  ingested_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (source, symbol, granularity, open_time),
  CHECK (low > 0 AND high >= low AND volume >= 0)
);

CREATE TABLE paper_accounts (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  name text NOT NULL CHECK (length(name) BETWEEN 1 AND 60),
  starting_cash numeric(38,18) NOT NULL CHECK (starting_cash > 0),
  cash numeric(38,18) NOT NULL CHECK (cash >= 0),
  peak_equity numeric(38,18) NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id)
);
-- Equity at the first valuation of each UTC day; the daily-loss limit measures from it.
CREATE TABLE account_days (
  org_id uuid NOT NULL, account_id uuid NOT NULL, day date NOT NULL,
  opening_equity numeric(38,18) NOT NULL,
  PRIMARY KEY (account_id, day),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id)
);
CREATE TABLE risk_policies (
  org_id uuid NOT NULL, account_id uuid PRIMARY KEY,
  max_order_notional numeric(38,18) NOT NULL, max_position_notional numeric(38,18) NOT NULL,
  max_gross_exposure numeric(38,18) NOT NULL, max_daily_loss numeric(38,18) NOT NULL,
  max_drawdown_pct numeric(5,2) NOT NULL CHECK (max_drawdown_pct BETWEEN 1 AND 50),
  max_open_positions int NOT NULL, max_orders_per_minute int NOT NULL,
  max_quote_age_seconds int NOT NULL CHECK (max_quote_age_seconds BETWEEN 1 AND 120),
  kill_switch boolean NOT NULL DEFAULT false,
  version int NOT NULL DEFAULT 1,
  updated_at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id)
);
CREATE TABLE positions (
  org_id uuid NOT NULL, account_id uuid NOT NULL, symbol text NOT NULL,
  quantity numeric(38,18) NOT NULL CHECK (quantity >= 0),
  average_cost numeric(38,18) NOT NULL,
  PRIMARY KEY (account_id, symbol),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id)
);
CREATE TABLE orders (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL, account_id uuid NOT NULL,
  client_order_id text NOT NULL CHECK (length(client_order_id) BETWEEN 8 AND 64),
  symbol text NOT NULL,
  side text NOT NULL CHECK (side IN ('Buy','Sell')),
  type text NOT NULL CHECK (type IN ('Market','Limit')),
  quantity numeric(38,18) NOT NULL,
  limit_price numeric(38,18),
  status text NOT NULL CHECK (status IN ('Open','Filled','Cancelled','Rejected')),
  reasons jsonb NOT NULL DEFAULT '[]',
  quote_bid numeric(38,18), quote_ask numeric(38,18), quote_as_of timestamptz, quote_source text,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (account_id, client_order_id),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, account_id) REFERENCES paper_accounts (org_id, id)
);
CREATE INDEX ON orders (account_id, created_at DESC);
CREATE INDEX ON orders (status) WHERE status = 'Open';
CREATE TABLE executions (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL, order_id uuid NOT NULL, account_id uuid NOT NULL,
  symbol text NOT NULL, side text NOT NULL,
  quantity numeric(38,18) NOT NULL CHECK (quantity > 0),
  price numeric(38,18) NOT NULL CHECK (price > 0),
  fee numeric(38,18) NOT NULL CHECK (fee >= 0),
  realized_pnl numeric(38,18) NOT NULL,
  quote_source text NOT NULL, quote_as_of timestamptz NOT NULL,
  executed_at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, order_id) REFERENCES orders (org_id, id)
);
CREATE INDEX ON executions (account_id, executed_at DESC);
CREATE TABLE backtests (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  symbol text NOT NULL, granularity int NOT NULL,
  request jsonb NOT NULL, result jsonb NOT NULL,
  data_source text NOT NULL, data_sha256 text NOT NULL,
  bars int NOT NULL, missing_bars int NOT NULL,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ON backtests (org_id, created_at DESC);
CREATE TABLE audit_log (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  user_id uuid REFERENCES users,
  action text NOT NULL,
  subject text,
  detail jsonb NOT NULL DEFAULT '{}',
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ON audit_log (org_id, id DESC);

DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['invitations','paper_accounts','account_days','risk_policies','positions','orders','executions','backtests','audit_log'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY tenant ON %I USING (org_id = current_org()) WITH CHECK (org_id = current_org())', t);
  END LOOP;
END $$;
ALTER TABLE organizations ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant ON organizations USING (id = current_org()) WITH CHECK (id = current_org());
ALTER TABLE memberships ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant ON memberships USING (org_id = current_org()) WITH CHECK (org_id = current_org());
CREATE POLICY own ON memberships FOR SELECT USING (user_id = current_app_user());

-- The only cross-tenant reads. Each returns the minimum needed to establish a tenant context.
CREATE FUNCTION open_order_refs() RETURNS TABLE (org_id uuid, order_id uuid, symbol text)
  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
  AS $$ SELECT o.org_id, o.id, o.symbol FROM orders o WHERE o.status = 'Open' ORDER BY o.created_at $$;
CREATE FUNCTION invested_account_refs() RETURNS TABLE (org_id uuid, account_id uuid)
  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
  AS $$ SELECT DISTINCT p.org_id, p.account_id FROM positions p WHERE p.quantity > 0 $$;
CREATE FUNCTION find_invitation(hash bytea) RETURNS TABLE (org_id uuid, email text, role text)
  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp
  AS $$ SELECT i.org_id, i.email, i.role FROM invitations i WHERE i.token_hash = hash AND i.accepted_at IS NULL AND i.expires_at > now() $$;
REVOKE ALL ON FUNCTION open_order_refs(), invested_account_refs(), find_invitation(bytea) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION open_order_refs(), invested_account_refs(), find_invitation(bytea) TO ynot_app;

GRANT USAGE ON SCHEMA public TO ynot_app;
GRANT SELECT, INSERT, UPDATE ON users, memberships, invitations, paper_accounts, risk_policies, positions, orders TO ynot_app;
GRANT SELECT, INSERT, DELETE ON sessions TO ynot_app;
-- Insert-only for the API: it has no permission to change or delete history.
GRANT SELECT, INSERT ON organizations, candles, account_days, executions, backtests, audit_log TO ynot_app;
