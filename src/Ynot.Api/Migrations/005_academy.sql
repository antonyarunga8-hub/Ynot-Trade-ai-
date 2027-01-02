-- Every marked attempt at a lesson check or the practical. Progress is worked out from these rows and never stored separately.
CREATE TABLE academy_attempts (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  org_id uuid NOT NULL, user_id uuid NOT NULL,
  item text NOT NULL, -- a lesson, or 'practical'
  version int NOT NULL, -- of the lesson text
  attempt int NOT NULL CHECK (attempt > 0),
  score int NOT NULL, total int NOT NULL CHECK (score BETWEEN 0 AND total),
  passed boolean NOT NULL,
  revise text[] NOT NULL, -- sections behind the wrong answers
  answers jsonb NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, user_id, item, attempt),
  FOREIGN KEY (org_id, user_id) REFERENCES memberships (org_id, user_id)
);
ALTER TABLE academy_attempts ENABLE ROW LEVEL SECURITY;
-- Private to the learner, also within the organization.
CREATE POLICY own ON academy_attempts USING (org_id = current_org() AND user_id = current_app_user()) WITH CHECK (org_id = current_org() AND user_id = current_app_user());
GRANT SELECT, INSERT ON academy_attempts TO ynot_app;
