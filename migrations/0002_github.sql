-- Discord snowflakes are unsigned 64-bit identifiers, not signed SQLite integers.
CREATE TABLE tracked_pr (
    repo_id       INTEGER NOT NULL,
    number        INTEGER NOT NULL,
    repository    TEXT NOT NULL,
    thread_id     TEXT NOT NULL,
    message_id    TEXT NOT NULL,
    state         TEXT NOT NULL CHECK(state IN ('draft', 'open', 'closed', 'merged')),
    created_at    INTEGER NOT NULL,
    closed_at     INTEGER,
    reminded_at   INTEGER,
    reminders     INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (repo_id, number)
);
CREATE INDEX tracked_pr_open ON tracked_pr (reminders, created_at) WHERE state='open';
CREATE INDEX tracked_pr_closed ON tracked_pr (closed_at) WHERE closed_at IS NOT NULL;

CREATE TABLE workflow_cursor (
    repo_id       INTEGER NOT NULL,
    workflow_id   INTEGER NOT NULL,
    ref_key       TEXT NOT NULL,
    run_number    INTEGER NOT NULL,
    attempt       INTEGER NOT NULL,
    conclusion    TEXT CHECK(conclusion IN ('failure', 'success')),
    PRIMARY KEY (repo_id, workflow_id, ref_key)
);

-- A runner going offline and a job remaining queued are both observed in episodes.
-- Keep the last episode even after resolution to distinguish a later recurrence.
CREATE TABLE infra_episode (
    subject       TEXT PRIMARY KEY NOT NULL,
    repository    TEXT,
    episode       INTEGER NOT NULL,
    active        INTEGER NOT NULL,
    first_seen    INTEGER NOT NULL,
    observations  INTEGER NOT NULL,
    name          TEXT NOT NULL,
    url           TEXT NOT NULL
);
CREATE INDEX infra_active ON infra_episode (repository, active);

-- Match the queue's typed payloads without duplicating queue state.
CREATE INDEX queue_pr_target ON queue (
    name, json_extract(payload,'$.repo_id'), json_extract(payload,'$.number'), state
) WHERE name='pull-request-deliveries' OR name='pull-request-reminders';
CREATE INDEX queue_workflow_scope ON queue (
    name, json_extract(payload,'$.repo_id'), json_extract(payload,'$.workflow_id'),
    json_extract(payload,'$.ref_key'), state, json_extract(payload,'$.run_number'), json_extract(payload,'$.attempt')
) WHERE name='workflow-deliveries' OR name='workflow-notifications';
CREATE INDEX queue_infra_subject ON queue (
    json_extract(payload,'$.subject'), json_extract(payload,'$.episode'), state
) WHERE name='infrastructure-notifications';
