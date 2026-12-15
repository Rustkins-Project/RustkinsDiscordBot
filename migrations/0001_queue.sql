CREATE TABLE queue (
 name TEXT NOT NULL, id TEXT NOT NULL, payload TEXT NOT NULL,
 created INTEGER NOT NULL, due INTEGER NOT NULL,
 state TEXT NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','failed','completed','cancelled')), attempts INTEGER NOT NULL DEFAULT 0,
 last_attempt INTEGER, last_error TEXT, completed INTEGER,
 PRIMARY KEY(name,id)
);
CREATE INDEX queue_due ON queue(name,state,due);
CREATE INDEX queue_created ON queue(name,created);
CREATE TABLE checkpoints(name TEXT PRIMARY KEY, success INTEGER NOT NULL);
CREATE INDEX queue_attempt ON queue(name,last_attempt);
