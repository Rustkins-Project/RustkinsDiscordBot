# RustkinsDiscordBot

Bot Discord interne de l’équipe Rustkins. Il suit les PR et GitHub Actions, permet aux agents de demander une décision aux développeurs et publie le bilan quotidien de RustkinsActivity. Un processus Rust regroupe la Gateway Discord (Serenity et Poise), le serveur HTTP Axum et les tâches Tokio. SQLx assure la persistance dans SQLite. Ollama peut produire une synthèse locale après le bilan factuel.

[Cahier des charges](docs/01-cahier-des-charges.md) · [Architecture](docs/02-architecture.md) · [Client Skills](docs/03-rustkins-skills-client-integration.md) · [Parité des tests](docs/04-registre-tests-rust.md) · [Recette Rust](docs/05-recette-rust.md)

## Démarrage avec Docker Compose

1. Copier [`.env.example`](.env.example) vers `.env`. Renseigner les identités GitHub et Discord des trois membres, les cinq forums, la GitHub App et les jetons privés décrits ci-dessous. Le fichier PEM monté en lecture seule doit être lisible par l’UID 10001 du conteneur.
2. Installer le bot et ses commandes sur le serveur Discord. Laisser « Interactions Endpoint URL » vide pour recevoir les interactions via la [Gateway](https://docs.discord.com/developers/interactions/receiving-and-responding). Activer les événements et les permissions de lecture de la GitHub App décrits aux jalons D1 à D5.
3. Exécuter `docker compose up --build -d`, puis contrôler `docker compose ps -a` et `curl --fail http://127.0.0.1:8080/health/ready`. La migration doit se terminer avec succès. Seul le chemin `/webhooks/github` est à publier par le proxy HTTPS.

**Base de données** — Compose utilise le volume `bot-rust-data`. Le schéma Rust part d’une base neuve. La migration refuse les bases EF Core. Conserver séparément les éventuels volumes de la [version .NET](https://github.com/Rustkins-Project/RustkinsDiscordBot/tree/legacy-dotnet). Les anciennes questions et leurs identifiants locaux ne sont pas importés.

## Jalon D1 : suivi des pull requests

Le bot reçoit les webhooks GitHub sur `POST /webhooks/github`. La GitHub App doit être installée uniquement sur les dépôts suivis et disposer des permissions **Pull requests: Read**, **Issues: Read**, **Checks: Read** et **Metadata: Read**. Activer les événements `pull_request`, `pull_request_review`, `pull_request_review_comment`, `issue_comment`, `check_run` et `check_suite`. Configurer l'URL webhook HTTPS et le secret distinct du jeton Discord. Les reviews et merges restent dans GitHub.

Les cinq ID `DISCORD_*_CHANNEL_ID` doivent désigner des **canaux Forum** du serveur. Le bot crée un post par PR, rappel, alerte et page de bilan ; le premier message appartient au fil créé. Il doit pouvoir voir les forums, lire l'historique, envoyer des messages dans les fils et disposer de **Send Messages** dans chaque forum pour créer les posts. Désactiver l'obligation de tag sur ces forums : le bot ne choisit pas de tag. Les marqueurs dans le titre et le message permettent de retrouver un post après une réponse Discord perdue, y compris s'il est archivé. Après remplacement d'un ancien canal texte, renseigner l'ID du nouveau forum dans `.env`.

Dans `.env`, renseigner `GITHUB_APP_ID`, `GITHUB_INSTALLATION_ID`, `GITHUB_PRIVATE_KEY_FILE` (chemin hôte absolu vers la clé PEM), `GITHUB_WEBHOOK_SECRET`, `GITHUB_ALLOWED_REPOSITORY_0` au format `owner/repo`, `DISCORD_GUILD_ID` et `DISCORD_PULL_REQUESTS_CHANNEL_ID`. Les comptes GitHub des trois membres configurés dans `TEAM_USER_*` servent à cibler les mentions. Ajouter d'autres dépôts autorisés par `GitHub__AllowedRepositories__1`, etc. dans l'environnement du service si nécessaire.

Les migrations SQL créent le suivi des PR et les files de livraisons et de rappels. Le worker reprend les opérations en attente après redémarrage, actualise l'état via l'API GitHub et modifie le message Discord associé. Une livraison dispose de cinq tentatives au total avec délai croissant en cas d’erreur temporaire ; consulter les logs structurés pour les échecs définitifs. Les rappels sont configurés par `PULL_REQUEST_REMINDER_DELAY_HOURS`, `PULL_REQUEST_REMINDER_INTERVAL_HOURS` et `PULL_REQUEST_MAX_AUTOMATIC_REMINDERS` (48, 48 et 2 par défaut).

Le proxy doit exposer uniquement `/webhooks/github` en HTTPS public et limiter le trafic entrant ; `/internal/*` reste privé. Le webhook rejette les signatures absentes ou invalides et accepte rapidement les livraisons autorisées dans SQLite. Un message PR utilise un marqueur interne pour retrouver un envoi Discord dont l'accusé de réception local a été perdu.

## Jalon D2 : questions des clients IA

Chaque développeur dispose d'un jeton client IA associé à son login GitHub dans `InternalApi__Clients`. Renseigner `AI_CLIENT_0_GITHUB_LOGIN`, `AI_CLIENT_0_TOKEN` (32 caractères minimum) et `DISCORD_AGENT_QUESTIONS_CHANNEL_ID` dans `.env`. Le login doit figurer parmi les trois membres de `TEAM_USER_*`. `AI_QUESTIONS_MAX_PER_HOUR` limite les créations par client (20 par défaut). Ajouter d'autres clients avec les index `1`, `2`, etc. dans l'environnement du service. Les jetons donnent accès aux questions de leur seul propriétaire ; le jeton de service de `/internal/status` n'autorise pas ces routes.

Un agent crée une question par `POST /internal/questions` avec `Authorization: Bearer <jeton client IA>` et un corps JSON comme ci-dessous. Le bot enregistre la question avant de répondre `202`, puis crée un post dans le forum configuré : ce post est directement le fil de discussion. Si la question dépasse un message Discord, son contenu intégral est publié en plusieurs parties dans ce fil. `GET /internal/questions/{questionId}` renvoie l'état et la réponse validée lorsqu'elle existe.

```json
{
  "idempotency_key": "550e8400-e29b-41d4-a716-446655440000",
  "title": "Choix de conception",
  "question": "Quelle option retenons-nous ?",
  "context": "Résumé de la situation",
  "references": [{ "label": "PR", "url": "https://github.com/owner/repo/pull/123" }]
}
```

Dans le thread Discord, un membre de l'équipe sélectionne un message et utilise la commande contextuelle « Valider comme réponse ». Le bot vérifie son ID Discord, le thread et la question en attente, puis conserve le texte exact du message sélectionné. Une discussion ordinaire ne valide rien. Le traitement différé et les notifications reprennent après redémarrage ; après cinq échecs, l'opération apparaît dans la file en erreur de `/internal/status` et le statut de publication de la question vaut `failed`.

Pour l'intégration avec le skill disponible `rustkins-ask-team` sous Codex et Claude Code (contrat JSON, idempotence, reprise des questions, identité et gestion UTF-8), consulter [le guide client](docs/03-rustkins-skills-client-integration.md). Il documente l'API **existante**, sans nouvelle fonctionnalité côté bot.

## Jalon D3 : alertes GitHub Actions

Accorder à la GitHub App la permission **Actions: Read** et activer l'événement webhook `workflow_run`. Renseigner `DISCORD_CI_ALERTS_CHANNEL_ID` dans `.env` avec l'ID du canal Discord dédié. Le bot accepte uniquement `workflow_run.completed` des dépôts autorisés. Pour un échec, il récupère les noms des jobs de la tentative exacte et publie le dépôt, le workflow, la branche ou PR, le SHA court, le statut et le lien GitHub Actions. Si les noms des jobs sont indisponibles, l'alerte part sans eux. Le bot ne demande ni ne publie les logs des jobs.

SQLite conserve la dernière tentative traitée par dépôt, workflow et branche ou PR. Un succès ordinaire reste silencieux ; un succès après un échec annoncé produit une seule notification de rétablissement. Les livraisons dupliquées, les tentatives antérieures et les événements `cancelled` ne créent pas de fausse transition. Les envois Discord sont repris après redémarrage avec au plus cinq tentatives et un marqueur de déduplication.

## Jalon D4 : monitoring GitHub Actions

Renseigner `DISCORD_INFRASTRUCTURE_CHANNEL_ID` dans `.env`. Le suivi des runners est facultatif : pour en suivre un, ajouter `Monitoring__Runners__0__Organization` et `Monitoring__Runners__0__Id` dans `.env`. Le runner est identifié par son ID GitHub dans l'organisation ; d'autres runners peuvent être ajoutés avec les index `1`, `2`, etc. La GitHub App doit disposer de la permission d'organisation **Self-hosted runners: Read** pour consulter les runners configurés. Le suivi des jobs utilise la permission de dépôt **Actions: Read** déjà nécessaire à D3 et ne concerne que `GitHub__AllowedRepositories`.

Le bot sonde GitHub toutes les `MONITORING_RUNNER_POLL_MINUTES` minutes (5 par défaut). Il annonce un runner après `MONITORING_RUNNER_OFFLINE_CONSECUTIVE_CHECKS` observations `offline` consécutives (2 par défaut), puis son retour `online` si l'alerte a été publiée. Un job `queued` est annoncé après `MONITORING_QUEUED_JOB_THRESHOLD_MINUTES` minutes observées (20 par défaut). L'API des jobs ne fournit pas de date de mise en attente fiable : le compteur commence à la première observation par le bot et survit aux redémarrages. Une notification de résolution du job est possible avec `MONITORING_NOTIFY_QUEUED_JOB_RESOLUTION=true` (désactivée par défaut). Les états et notifications sont conservés dans SQLite ; les messages Discord ont un marqueur de reprise, avec cinq tentatives au maximum. Une erreur de lecture GitHub n'est pas traitée comme un retour à la normale.

## Point d’activité quotidien et rapport IA

Le bot lit chaque matin les fiches Markdown du dépôt `Rustkins-Project/RustkinsActivity` via la GitHub App, puis publie dans un canal Discord dédié les activités groupées par profil avec leur titre, leur type et leur statut. Ces fiches sont créées et mises à jour par la **CLI RustkinsActivity**, pilotée par le skill commun Codex/Claude Code du dépôt [RustkinsSkills](https://github.com/Rustkins-Project/RustkinsSkills). Le bot est **consommateur en lecture seule** : il ne crée, ne clôture ni ne corrige les activités et ne gère pas leurs brouillons locaux. Pour l'installation et la récupération des publications Git, consulter les README d'Activity et de Skills. La liste factuelle contient les activités encore actives (`in_progress`, `blocked`, `paused`) et celles dont `updated_at` est compris dans la période du rapport. Avec l'horaire par défaut, cette période va de 09:00 la veille à 09:00 le jour de publication, en heure de Paris.

Renseigner `DISCORD_ACTIVITIES_CHANNEL_ID`. L’horaire local par défaut est 09:00 dans le fuseau `Europe/Paris` ; il peut être modifié avec `ACTIVITY_DIGEST_HOUR`, `ACTIVITY_DIGEST_MINUTE` et `ACTIVITY_DIGEST_TIME_ZONE`. Le dépôt, la branche et la fenêtre récente sont configurables avec `ACTIVITY_DIGEST_REPOSITORY`, `ACTIVITY_DIGEST_BRANCH` et `ACTIVITY_DIGEST_RECENT_HOURS`. La GitHub App doit être installée sur le dépôt d’activités avec la permission **Contents: Read**.

Après la liste factuelle, le bot publie un **rapport IA** de la même période, dans le fuseau configuré. Seules les fiches dont `updated_at` tombe dans cette période alimentent le modèle, même si les activités encore actives apparaissent toujours dans la liste factuelle. Chaque personne dispose d'un encart Discord avec quatre rubriques : travaux terminés, travaux en cours, blocages et points de vigilance. Ollama propose un paragraphe de synthèse par rubrique ; une rubrique inutilisable est remplacée par un bilan thématique tiré des fiches. Un rapport illisible reste en échec jusqu’au rejeu manuel. Les profils présents dans le journal restent visibles même sans fiche mise à jour sur la période. Le rapport IA et son état de publication sont conservés dans SQLite afin que les reprises restent idempotentes. Une indisponibilité du moteur IA n’empêche pas la publication de la liste factuelle.

Le [client de synthèse](src/activity/ollama.rs) utilise l’API locale Ollama. Seuls le titre, le statut et les rubriques utiles des fiches d'activité sont envoyés au modèle : aucune conversation Discord, aucun log GitHub Actions et aucune donnée du produit Rustkins ne l'alimentent. `docker compose up --build -d` démarre la version épinglée d'Ollama, attend son état de santé et télécharge une fois le modèle `qwen3:4b` dans le volume `ollama-data`. Le service d'initialisation compare ensuite le digest exposé par `/api/tags` avec `OLLAMA_MODEL_DIGEST` et échoue s'ils diffèrent. Le bot refait ce contrôle avant chaque génération et refuse d'utiliser un modèle non conforme ; la publication factuelle reste indépendante et continue même si le téléchargement ou cette vérification échoue. `OLLAMA_MODEL`, `OLLAMA_TIMEOUT_SECONDS`, `OLLAMA_MAX_OUTPUT_TOKENS` et `ACTIVITY_SUMMARY_MAX_INPUT_CHARACTERS` permettent d’ajuster le modèle et ses limites. `ACTIVITY_SUMMARY_ENABLED=false` désactive le rapport IA dans le bot.

Les publications factuelle et synthétique apparaissent séparément dans `/internal/status` sous les noms `activity-digest-publications` et `activity-summary-publications`, avec dernière tentative, dernière erreur, prochaine échéance et dernier succès. Une publication factuelle passe en file d'erreur après cinq pannes temporaires ou dès une erreur déterministe. La synthèse continue au contraire ses retries tant que la panne est temporaire ; une erreur déterministe peut être rejouée par la route administrative de requeue après correction de sa cause.

## Rétention et audit

Le nettoyage quotidien applique `RETENTION_CLOSED_PR_DAYS=90`, `RETENTION_WEBHOOK_DELIVERY_DAYS=7`, `RETENTION_NOTIFICATION_HISTORY_DAYS=30` et `RETENTION_AUDIT_DAYS=90` par défaut. `RETENTION_QUESTIONS_DAYS=0` conserve les questions et réponses sans expiration automatique ; une valeur positive supprime les questions anciennes après la fin des publications et notifications en attente. La durée des PR fermées démarre à leur première fermeture observée par le bot ; une réouverture remet ce compteur à zéro. Les livraisons encore en attente et les alertes actives sont conservées. Les validations de réponse acceptées et refusées sont auditées avec l'ID Discord du validateur, l'issue, la référence et l'heure, sans enregistrer le texte de la réponse dans l'audit.

Les dates de rétention sont indexées sous forme d'epoch UTC. Chaque catégorie est supprimée directement en SQL par lots atomiques de 500 lignes, sans transaction globale ni chargement de l'historique en mémoire. Les règles corrélées préservent en SQL les PR ayant une livraison en attente, les alertes encore actives et les questions dont une publication ou une notification reste à terminer.

## Développement

Installer rustup, un compilateur C pour SQLite et la commande `openssl` pour le test de la GitHub App. La version Rust est fixée dans [rust-toolchain.toml](rust-toolchain.toml). Les tests par défaut utilisent des serveurs HTTP locaux et des identifiants fictifs.

```sh
cargo fmt --all -- --check
cargo clippy --locked --all-targets -- -D warnings
cargo test --locked --all-targets
cargo build --locked --release
```

Pour démarrer sans Docker, fournir les valeurs de `.env.example` dans l’environnement du processus. Le binaire accepte aussi les noms hiérarchiques utilisés par Compose, prioritaires sur leurs alias. Les variables de liste sont indexées. Pour ajouter un client, définir par exemple `InternalApi__Clients__1__GitHubLogin` et `InternalApi__Clients__1__Token`. Les jetons de service et clients sont uniques et longs d’au moins 32 caractères.

```sh
export BOT_DB="$PWD/bot-rust.db"
export RUSTKINS_ENVIRONMENT=Development
cargo run --locked -- --migrate
cargo run --locked
```

Par défaut, le serveur écoute `127.0.0.1:8080`. La variable `RUSTKINS_LISTEN` change cette adresse. Le bot utilise uniquement l’intent `Guilds`. La configuration `Discord__EnableGateway=false` désactive la Gateway et l’inscription des commandes. Les tâches périodiques et la publication REST restent actives.

En développement, consulter le [document OpenAPI](http://127.0.0.1:8080/openapi/v1.json) ou [Scalar](http://127.0.0.1:8080/scalar/v1). Le test facultatif `cargo test --locked --lib questions::tests::rustkins_skills_client -- --ignored --exact` utilise Python 3 et un clone voisin de RustkinsSkills, configurable avec `RUSTKINS_SKILLS_CHECKOUT`.

La connexion SQLite vaut `Data Source=bot.db` en développement. Le processus de service ne modifie pas le schéma : `/health/ready` renvoie 503 tant que la migration n'a pas été appliquée. `/health/live` vérifie seulement le processus. `/internal/status` exige `Authorization: Bearer <InternalApi__ServiceToken>` et expose, pour chaque file durable, les nombres `pending`/`failed`, la plus ancienne échéance et le dernier succès ; les files d'activité ajoutent la dernière tentative et la dernière erreur. Pour rejouer idempotemment toutes les opérations en échec d'une file après correction de la cause, appeler `POST /internal/status/queues/{queue}/requeue` avec le même jeton ; les noms de files sont ceux retournés par le statut. Chaque passage en file d'erreur est aussi journalisé au niveau `Error`. OpenAPI et Scalar sont accessibles en environnement de développement.

## Déploiement

Renseigner `.env` à partir de `.env.example`, puis lancer `docker compose up --build -d`. Le service `migrate` applique les migrations avant le démarrage du bot. Le volume nommé `bot-rust-data` conserve SQLite. Le port HTTP n'est publié que sur `127.0.0.1:8080` pour le proxy local. Configurer le proxy pour exposer `/webhooks/github` en HTTPS et pour réserver `/internal/*` au réseau interne/VPN des clients IA. Les canaux Discord sont créés manuellement.

L'image Ollama est verrouillée par version et digest dans `compose.yaml` et `.env.example`. Le modèle est verrouillé séparément par `OLLAMA_MODEL_DIGEST`. Pour mettre à jour cette chaîne, relever la nouvelle version stable sur les releases officielles Ollama, récupérer le digest multiarchitecture de l'image auprès du registre Docker et le digest complet de la variante du modèle auprès du registre Ollama. Modifier ensemble `OLLAMA_IMAGE`, `OLLAMA_MODEL` et `OLLAMA_MODEL_DIGEST`, puis valider le couple exact avant le déploiement :

```sh
docker compose pull ollama
docker compose build ollama-model
docker compose run --rm ollama-model
```

La dernière commande télécharge le modèle, interroge `/api/tags` et retourne un code non nul si le nom ou le digest installé ne correspond pas. Conserver les trois valeurs épinglées dans le commit qui a validé la mise à jour ; une surcharge dans `.env` doit toujours mettre à jour le modèle et son digest ensemble.

### Essai local sur un serveur Discord de test

Créer une application Discord dédiée, l'installer sur le serveur de test et lui donner accès aux cinq canaux configurés (PR, questions, alertes CI, infrastructure, activités). Créer une GitHub App de test, l'installer sur les dépôts suivis et sur `RustkinsActivity`, puis renseigner les permissions et événements indiqués dans les sections D1, D3 et « Point d’activité quotidien ». Le suivi d'un runner d'organisation est facultatif. Copier `.env.example` vers `.env`, remplir les valeurs vides et indiquer dans `GITHUB_PRIVATE_KEY_FILE` le chemin absolu du fichier PEM téléchargé. Les trois membres configurés doivent avoir des IDs Discord et logins GitHub distincts ; le login du client IA doit être celui de l'un d'eux. Garder `.env` et le PEM hors de Git.

```powershell
Copy-Item .env.example .env
# Renseigner .env avant de continuer.
docker compose up --build -d
docker compose ps
Invoke-RestMethod http://127.0.0.1:8080/health/ready
docker compose logs --tail 100 bot
```

Pour recevoir les webhooks GitHub sur ce poste, configurer l'URL webhook de la GitHub App avec un relais HTTPS de test qui transmet les requêtes, leurs en-têtes et leur corps vers `http://127.0.0.1:8080/webhooks/github`. Seul ce chemin doit être relayé ; l'API interne reste accessible localement. Arrêter l'essai avec `docker compose down` ; le volume SQLite est conservé.

La CI contrôle rustfmt, Clippy, les tests et leur parité avec le registre, la couverture, la compilation Release, le double passage des migrations et le démarrage du conteneur. Les logs sont émis en JSON.

Sauvegarder régulièrement le volume `bot-rust-data` avec un outil de sauvegarde SQLite en ligne, ou arrêter le bot et l'étape de migration avant de copier les fichiers de la base. Tester la restauration dans un volume isolé, appliquer `--migrate`, puis vérifier `/health/ready` avant de remplacer le volume de production. Pour tourner les secrets, mettre à jour un jeton à la fois dans le gestionnaire de secrets et `.env`, redémarrer le bot, puis révoquer l'ancien jeton. Coordonner le changement du secret webhook avec la configuration de la GitHub App ; remplacer le fichier PEM monté lors d'une rotation de sa clé privée. Ne pas conserver les anciennes valeurs dans Git ni dans les logs.
