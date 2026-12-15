CREATE TABLE questions (
    id TEXT PRIMARY KEY NOT NULL,
    owner TEXT NOT NULL COLLATE NOCASE,
    request_key TEXT NOT NULL,
    request_hash BLOB NOT NULL,
    title TEXT NOT NULL,
    question TEXT NOT NULL,
    context TEXT NOT NULL,
    links TEXT NOT NULL,
    created INTEGER NOT NULL,
    guild TEXT,
    forum TEXT,
    thread TEXT UNIQUE,
    message TEXT,
    answer TEXT,
    answer_url TEXT,
    author TEXT,
    validator TEXT,
    validated INTEGER,
    UNIQUE(owner, request_key),
    CHECK ((thread IS NULL AND guild IS NULL AND forum IS NULL AND message IS NULL)
        OR (thread IS NOT NULL AND guild IS NOT NULL AND forum IS NOT NULL AND message IS NOT NULL)),
    CHECK ((validated IS NULL AND answer IS NULL AND answer_url IS NULL AND author IS NULL AND validator IS NULL)
        OR (validated IS NOT NULL AND answer IS NOT NULL AND answer_url IS NOT NULL
            AND author IS NOT NULL AND validator IS NOT NULL AND thread IS NOT NULL))
);
CREATE INDEX questions_created ON questions(created);
CREATE TABLE audit (
    id TEXT PRIMARY KEY NOT NULL,
    occurred INTEGER NOT NULL,
    actor TEXT NOT NULL,
    action TEXT NOT NULL,
    outcome TEXT NOT NULL,
    reference TEXT NOT NULL
);
CREATE INDEX audit_occurred ON audit(occurred);
