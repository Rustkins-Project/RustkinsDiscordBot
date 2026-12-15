//! Discord boundary. The gateway is optional; the durable workers use REST independently.
mod forums;
mod gateway;
pub mod text;

use crate::{Config, Discord};
pub(crate) use forums::missing;
pub use gateway::gateway;
use std::sync::Arc;

pub fn new(cfg: &Config) -> Arc<dyn Discord> {
    Arc::new(forums::Forums::new(
        serenity::http::Http::new(&cfg.bot_token),
        cfg.guild,
    ))
}

#[cfg(test)]
pub(crate) mod fixtures;
#[cfg(test)]
mod tests;
