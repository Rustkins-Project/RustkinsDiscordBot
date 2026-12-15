use super::Question;
use crate::{
    App, Location, Post,
    discord::text::{truncate, units},
};
use anyhow::Result;
use uuid::Uuid;

const PREVIEW: usize = 1900;
const CHUNK: usize = 1800;

fn safe(text: &str) -> String {
    text.replace('@', "@\u{200b}")
}

fn full_question(question: &Question) -> String {
    let mut body = format!(
        "**Question {}: {}**\nDemandée par {} · Statut : {}\nQuestion : {}\nContexte : {}\n",
        question.id,
        safe(&question.title),
        safe(&question.owner),
        question.status(),
        safe(&question.question),
        safe(&question.context)
    );
    for link in &question.links.0 {
        body.push_str(&format!("{} : {}\n", safe(&link.label), link.url));
    }
    body
}

fn parts(mut full: &str, marker: &str) -> Vec<String> {
    if units(full) + units(marker) <= PREVIEW {
        return Vec::new();
    }
    let mut chunks = Vec::new();
    while !full.is_empty() {
        let mut part = truncate(full, CHUNK);
        if part.is_empty() {
            // Pathological combining sequences may span more than an entire message.
            // Keep every scalar and guarantee progress, even in this case.
            let mut size = 0;
            let end = full
                .char_indices()
                .find(|(_, c)| {
                    size += c.len_utf16();
                    size > CHUNK
                })
                .map_or(full.len(), |(i, _)| i);
            part = &full[..end];
        }
        chunks.push(part);
        full = &full[part.len()..];
    }
    chunks
        .iter()
        .enumerate()
        .map(|(i, chunk)| {
            format!(
                "Question complète · partie {}/{}\n{chunk}\n",
                i + 1,
                chunks.len()
            )
        })
        .collect()
}

pub(super) async fn send(app: &App, question: &Question) -> Result<Location> {
    let id = Uuid::parse_str(&question.id)?.simple();
    let marker = format!("[rustkins-question:{id}]");
    let full = full_question(question);
    let mut visible = full.clone();
    if let Some(answer) = &question.answer {
        visible.push_str(&format!("Réponse validée : {}\n", safe(answer)));
    }
    let content = truncate(&visible, PREVIEW - units(&marker)).to_owned();
    let post = Post {
        forum: app.cfg.questions_forum,
        title: question.title.clone(),
        content,
        marker: marker.clone(),
        since: question.created,
        ..Default::default()
    };
    let mut previous = question.location()?;
    loop {
        let location = app
            .discord
            .post(post.clone(), previous, question.validated.is_some())
            .await?;
        if previous != Some(location) {
            for (index, part) in parts(&full, &marker).iter().enumerate() {
                let suffix = format!("[rustkins-question-part:{id}:{index}]");
                app.discord
                    .reply(location.thread, part, &suffix, question.created)
                    .await?;
            }
        }
        if let (Some(validator), Some(validated)) = (&question.validator, question.validated) {
            let prefix = format!("Réponse validée par <@{validator}>. ");
            let suffix = format!("[rustkins-question-answer:{id}]");
            match app
                .discord
                .reply(location.thread, &prefix, &suffix, validated)
                .await
            {
                // A moderator may delete the thread between the edit and the notice.
                // Reconcile once by marker, and never retry permissions errors.
                Err(err) if previous == Some(location) && crate::discord::missing(&err) => {
                    previous = None;
                    continue;
                }
                result => result?,
            }
        }
        return Ok(location);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn p04_u14_question_parts_are_lossless() {
        let text = format!(
            "{}🦀{}{}\nhttps://ex.net",
            "Q".repeat(1799),
            "e\u{301}".repeat(1100),
            "C".repeat(1999)
        );
        let parts = parts(&text, "[rustkins-question:abc]");
        assert!(parts.len() > 1);
        let mut reconstructed = String::new();
        for part in parts {
            assert!(units(&part) + 65 <= 2000);
            let (_, body) = part.split_once('\n').unwrap();
            reconstructed.push_str(body.strip_suffix('\n').unwrap());
        }
        assert_eq!(reconstructed, text);
    }

    #[test]
    fn p04_u18_short_question() {
        assert!(parts("Question ?", "[rustkins-question:abc]").is_empty());
    }
}
