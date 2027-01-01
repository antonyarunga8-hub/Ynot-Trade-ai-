-- One row per training attempt. Failed and rejected attempts stay, because they count towards how lucky a good result is.
CREATE TABLE models (
  id uuid PRIMARY KEY,
  org_id uuid NOT NULL REFERENCES organizations,
  number int NOT NULL CHECK (number > 0),
  kind text NOT NULL CHECK (kind IN ('Logistic','BoostedTrees')),
  symbol text NOT NULL,
  granularity int NOT NULL,
  horizon int NOT NULL CHECK (horizon BETWEEN 1 AND 24),
  bars int NOT NULL,
  status text NOT NULL DEFAULT 'Training' CHECK (status IN ('Training','Passed','Rejected','Error')),
  error text,
  report jsonb,
  artifact jsonb,
  data_source text, data_sha256 text, missing_bars int, trainer text,
  created_by uuid NOT NULL REFERENCES users,
  created_at timestamptz NOT NULL DEFAULT now(),
  retired_at timestamptz,
  UNIQUE (org_id, id), UNIQUE (org_id, number),
  CHECK (status NOT IN ('Passed','Rejected') OR (report IS NOT NULL AND artifact IS NOT NULL AND data_sha256 IS NOT NULL)),
  CHECK (status <> 'Passed' OR (report->>'passed')::boolean IS TRUE)
);
CREATE UNIQUE INDEX one_training_per_org ON models (org_id) WHERE status = 'Training';
ALTER TABLE models ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant ON models USING (org_id = current_org()) WITH CHECK (org_id = current_org());

-- A result is final. Afterwards a model can only be retired, and only once.
CREATE FUNCTION models_final() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF OLD.status <> 'Training' AND (OLD.retired_at IS NOT NULL OR to_jsonb(NEW) - 'retired_at' IS DISTINCT FROM to_jsonb(OLD) - 'retired_at') THEN
    RAISE EXCEPTION 'A finished model cannot be changed';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER models_final BEFORE UPDATE ON models FOR EACH ROW EXECUTE FUNCTION models_final();

GRANT SELECT, INSERT ON models TO ynot_app;
GRANT UPDATE (status, error, report, artifact, data_source, data_sha256, missing_bars, trainer, retired_at) ON models TO ynot_app;
