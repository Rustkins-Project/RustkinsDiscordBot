-- Delivery state lives in queue. Each frozen source and generated report can
-- outlive multiple delivery attempts without being recomputed.
CREATE TABLE activity_snapshots (
    report_date TEXT PRIMARY KEY NOT NULL,
    snapshot TEXT NOT NULL,
    summary TEXT
);
