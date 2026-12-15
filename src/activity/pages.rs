use chrono::Datelike;
use serde_json::json;

use super::{ollama::Summary, snapshot::Snapshot};
use crate::{
    Post,
    discord::text::{sanitize_without_emoji as sanitize, units},
};

impl Snapshot {
    fn page(&self, forum: u64, index: usize, summary: bool, content: String) -> Post {
        let (title, prefix) = if summary {
            ("Synthèse d'activité", "Synthèse du")
        } else {
            ("Point d'activité", "Détail des activités du")
        };
        let date = self.window.date.format("%d/%m/%Y");
        Post {
            forum,
            title: title.into(),
            content,
            marker: format!("{prefix} {date} — page {}", index + 1),
            since: self.window.since,
            ..Default::default()
        }
    }

    pub fn facts(&self, forum: u64) -> Vec<Post> {
        const MONTHS: [&str; 12] = [
            "janvier",
            "février",
            "mars",
            "avril",
            "mai",
            "juin",
            "juillet",
            "août",
            "septembre",
            "octobre",
            "novembre",
            "décembre",
        ];
        let date = self.window.date;
        let mut page = format!(
            "**Point d’activité — {} {} {}**",
            date.day(),
            MONTHS[date.month0() as usize],
            date.year()
        );
        let mut pages = Vec::new();
        if self.activities.is_empty() {
            page.push_str(&format!(
                "\nAucune activité active ou mise à jour depuis le {} (heure locale).",
                self.window.start.format("%d/%m/%Y à %H:%M")
            ));
        }
        let mut previous = String::new();
        for activity in &self.activities {
            let profile = activity.profile.to_lowercase();
            let header = format!("\n\n**{}**", sanitize(&activity.profile, 100));
            let line = format!(
                "\n- **{}** — {} · {}",
                sanitize(&activity.title, 300),
                activity.kind.label(),
                activity.status.label()
            );
            let mut first = previous != profile;
            if units(&page) + units(&line) + if first { units(&header) } else { 0 } > 1950 {
                pages.push(self.page(forum, pages.len(), false, page));
                page = "**Point d’activité (suite)**".into();
                first = true;
            }
            if first {
                page.push_str(&header);
            }
            page.push_str(&line);
            previous = profile;
        }
        pages.push(self.page(forum, pages.len(), false, page));
        pages
    }

    pub fn report(&self, forum: u64, summary: &Summary) -> Vec<Post> {
        const FIELDS: [(&str, &str); 4] = [
            ("Travaux terminés", "Aucun travail terminé déclaré."),
            ("Travaux en cours", "Aucun travail en cours déclaré."),
            ("Blocages", "Aucun blocage signalé."),
            ("Points de vigilance", "Aucun point de vigilance signalé."),
        ];
        let content = format!(
            "**Compte rendu du {} au {} (heure locale)**\n{}",
            self.window.start.format("%d/%m/%Y à %H:%M"),
            self.window.end.format("%d/%m/%Y à %H:%M"),
            sanitize(&summary.overview, 900)
        );
        if summary.members.is_empty() {
            return vec![self.page(forum, 0, true, content)];
        }
        summary
            .members
            .iter()
            .enumerate()
            .map(|(index, member)| {
                let fields: Vec<_> = FIELDS
                    .iter()
                    .zip(&member.sections)
                    .map(|((name, default), value)| {
                        let value = sanitize(value, 900);
                        let text = if value.trim().is_empty() {
                            *default
                        } else {
                            &value
                        };
                        json!({"name": name, "value": text, "inline": false})
                    })
                    .collect();
                let mut page = self.page(forum, index, true, content.clone());
                page.embeds
                    .push(json!({"title": sanitize(&member.profile, 200), "fields": fields}));
                page
            })
            .collect()
    }
}
