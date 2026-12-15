use anyhow::{Context, Result};
use chrono::{DateTime, Duration, FixedOffset, NaiveDate, NaiveTime, TimeZone};
use chrono_tz::Tz;
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;

use super::source::Activity;
use crate::Config;

#[derive(Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Window {
    pub date: NaiveDate,
    pub since: i64,
    pub start: DateTime<FixedOffset>,
    pub end: DateTime<FixedOffset>,
}

#[derive(Debug, Serialize, Deserialize, PartialEq, Eq)]
pub(super) struct Snapshot {
    pub window: Window,
    pub profiles: Vec<String>,
    pub activities: Vec<Activity>,
}

// A skipped wall time advances to the first valid minute. Like TimeZoneInfo,
// use the later (standard time) instant during a repeated hour in Paris.
fn local(zone: Tz, date: NaiveDate, time: NaiveTime) -> Result<DateTime<Tz>> {
    let mut instant = date.and_time(time);
    for _ in 0..=24 * 60 {
        if let Some(value) = zone.from_local_datetime(&instant).latest() {
            return Ok(value);
        }
        instant = instant
            .checked_add_signed(Duration::minutes(1))
            .context("invalid date")?;
    }
    anyhow::bail!("no valid activity publication time")
}

impl Window {
    pub fn new(cfg: &Config, date: NaiveDate) -> Result<Self> {
        let wall =
            NaiveTime::from_hms_opt(cfg.hour, cfg.minute, 0).context("invalid activity time")?;
        let end = local(cfg.timezone, date, wall)?;
        let start = if cfg.recent_hours == 24 {
            local(
                cfg.timezone,
                date.pred_opt().context("missing previous day")?,
                wall,
            )?
        } else {
            end.checked_sub_signed(Duration::hours(cfg.recent_hours))
                .context("invalid activity period")?
        };
        let since = local(cfg.timezone, date, NaiveTime::MIN)?.timestamp_millis();
        Ok(Self {
            date,
            since,
            start: start.fixed_offset(),
            end: end.fixed_offset(),
        })
    }

    pub fn includes(&self, activity: &Activity) -> bool {
        self.start <= activity.updated_at && activity.updated_at < self.end
    }

    pub fn freeze(self, mut activities: Vec<Activity>) -> Snapshot {
        // Remember every known profile, including profiles with no recent cards.
        let mut profiles = BTreeMap::new();
        for activity in &activities {
            profiles
                .entry(activity.profile.to_lowercase())
                .or_insert_with(|| activity.profile.clone());
        }
        activities.retain(|a| a.status.active() || self.includes(a));
        activities.sort_by_cached_key(|a| (a.profile.to_lowercase(), a.title.to_lowercase()));
        Snapshot {
            window: self,
            profiles: profiles.into_values().collect(),
            activities,
        }
    }
}
