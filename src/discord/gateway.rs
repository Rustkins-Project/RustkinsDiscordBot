use crate::{
    App,
    questions::{self, Selection},
};
use anyhow::Result;
use serenity::all::{Client, EditInteractionResponse, GatewayIntents, GuildId, Http, Message};
use std::time::Duration;

type Context<'a> = poise::Context<'a, App, anyhow::Error>;

const NAME: &str = "Valider comme réponse";
const WRONG_THREAD: &str = "Ce message n'appartient pas à une question de ce serveur.";
const ACCEPTED: &str = "Réponse validée. Le bot met à jour la question.";
const REFUSED: &str =
    "Validation refusée : question absente, déjà répondue, réponse vide ou accès non autorisé.";
const ERROR: &str = "La validation a échoué. Réessayez plus tard.";

async fn validate(app: &App, channel: u64, selection: Selection<'_>) -> &'static str {
    if selection.guild != app.cfg.guild || selection.thread != channel {
        return WRONG_THREAD;
    }
    match questions::answer(app, selection).await {
        Ok(true) => ACCEPTED,
        Ok(false) => REFUSED,
        Err(_) => {
            tracing::error!("Discord answer validation failed");
            ERROR
        }
    }
}

#[poise::command(context_menu_command = "Valider comme réponse", ephemeral)]
async fn validate_answer(ctx: Context<'_>, message: Message) -> Result<()> {
    let poise::Context::Application(command) = ctx else {
        return Ok(());
    };
    if command.interaction.data.name != NAME {
        return Ok(());
    }
    ctx.defer_ephemeral().await?;
    let result = validate(
        ctx.data(),
        ctx.channel_id().get(),
        Selection {
            guild: ctx.guild_id().map_or(0, GuildId::get),
            thread: message.channel_id.get(),
            message: message.id.get(),
            content: &message.content,
            author: message.author.id.get(),
            validator: ctx.author().id.get(),
        },
    )
    .await;
    command
        .interaction
        .edit_response(ctx.http(), EditInteractionResponse::new().content(result))
        .await?;
    Ok(())
}

async fn register(http: &Http, guild: GuildId) {
    let command = validate_answer()
        .create_as_context_menu_command()
        .expect("message command");
    loop {
        if let Ok(info) = http.get_current_application_info().await {
            http.set_application_id(info.id);
            // Upsert only our message command, preserving other application commands.
            if http.create_guild_command(guild, &command).await.is_ok() {
                return;
            }
        }
        tracing::warn!("Failed to register Discord answer command, retrying in two minutes");
        tokio::time::sleep(Duration::from_secs(120)).await;
    }
}

pub async fn gateway(app: App) -> Result<()> {
    if !app.cfg.gateway {
        return Ok(());
    }
    let cfg = app.cfg.clone();
    let framework = poise::Framework::builder()
        .options(poise::FrameworkOptions {
            commands: vec![validate_answer()],
            on_error: |error| {
                Box::pin(async move {
                    if let poise::FrameworkError::CommandStructureMismatch { ctx, .. } = error
                        && ctx.interaction.data.name == NAME
                    {
                        let reply = poise::CreateReply::default()
                            .content(REFUSED)
                            .ephemeral(true);
                        let _ = poise::Context::Application(ctx).send(reply).await;
                    }
                    tracing::warn!("Discord command failed");
                })
            },
            ..Default::default()
        })
        .setup(move |_, _, _| Box::pin(async move { Ok(app) }))
        .build();
    let mut client = Client::builder(&cfg.bot_token, GatewayIntents::GUILDS)
        .framework(framework)
        .await?;
    let http = client.http.clone();
    let run = client.start();
    tokio::pin!(run);
    tokio::select! {
        result = &mut run => result?,
        () = register(&http, GuildId::new(cfg.guild)) => run.await?,
    };
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::Arc;

    fn selected() -> Selection<'static> {
        Selection {
            guild: 1,
            thread: 40,
            message: 9,
            content: "Décision",
            author: 22,
            validator: 11,
        }
    }

    #[tokio::test]
    async fn p03_u16_disabled_gateway() {
        let mut app = crate::test_app().await;
        let cfg = Arc::make_mut(&mut app.cfg);
        cfg.gateway = false;
        cfg.bot_token.clear();
        tokio::time::timeout(Duration::from_millis(100), gateway(app))
            .await
            .unwrap()
            .unwrap();
    }

    #[test]
    fn p04_u07_only_the_named_message_command() {
        let command = validate_answer();
        assert_eq!(command.context_menu_name.as_deref(), Some(NAME));
        assert!(command.slash_action.is_none() && command.prefix_action.is_none());
        let registration =
            serde_json::to_value(command.create_as_context_menu_command().unwrap()).unwrap();
        assert_eq!(registration["type"], 3);
        assert!(command.ephemeral);
    }

    #[tokio::test]
    async fn p04_u08_storage_error_is_ephemeral() {
        let app = crate::test_app().await;
        app.db.close().await;
        assert_eq!(validate(&app, 40, selected()).await, ERROR);
        assert!(validate_answer().ephemeral);
    }

    #[tokio::test]
    async fn p04_u09_wrong_guild_or_channel_avoids_db() {
        let app = crate::test_app().await;
        app.db.close().await;
        assert_eq!(validate(&app, 41, selected()).await, WRONG_THREAD);
        assert_eq!(
            validate(
                &app,
                40,
                Selection {
                    guild: 2,
                    ..selected()
                }
            )
            .await,
            WRONG_THREAD
        );
    }
}
