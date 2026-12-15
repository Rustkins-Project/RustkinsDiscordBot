-- These operations share the parent's lifetime and are removed in the same statement.
CREATE TRIGGER delete_pr_reminders AFTER DELETE ON tracked_pr
BEGIN
    DELETE FROM queue
    WHERE name='pull-request-reminders'
      AND json_extract(payload,'$.repo_id')=OLD.repo_id
      AND json_extract(payload,'$.number')=OLD.number;
END;

CREATE TRIGGER delete_question_effects AFTER DELETE ON questions
BEGIN
    DELETE FROM queue WHERE name IN ('question-publications','question-answer-notices')
        AND id=OLD.id;
END;
