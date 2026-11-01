# RustkinsDiscordBot

Bot Discord interne de l'équipe Rustkins, indépendant du produit CI/CD Rustkins. Le [cahier des charges](docs/01-cahier-des-charges.md) définit les jalons D0 à D4 ; l'[architecture](docs/02-architecture.md) décrit les frontières Domain / Application / Infrastructure / API. Le dépôt implémente D0 (socle .NET 10, NetCord, SQLite, API interne, Docker), D1 (suivi des PR GitHub et rappels), D2 (questions des clients IA et validation Discord) et D3 (alertes GitHub Actions).

## Jalon D1 : suivi des pull requests

Le bot reçoit les webhooks GitHub sur `POST /webhooks/github`. La GitHub App doit être installée uniquement sur les dépôts suivis et disposer des permissions **Pull requests: Read**, **Issues: Read**, **Checks: Read** et **Metadata: Read**. Activer les événements `pull_request`, `pull_request_review`, `pull_request_review_comment`, `issue_comment`, `check_run` et `check_suite`. Configurer l'URL webhook HTTPS et le secret distinct du jeton Discord. Les reviews et merges restent dans GitHub.

Dans `.env`, renseigner `GITHUB_APP_ID`, `GITHUB_INSTALLATION_ID`, `GITHUB_PRIVATE_KEY_FILE` (chemin hôte absolu vers la clé PEM), `GITHUB_WEBHOOK_SECRET`, `GITHUB_ALLOWED_REPOSITORY_0` au format `owner/repo`, `DISCORD_GUILD_ID` et `DISCORD_PULL_REQUESTS_CHANNEL_ID`. Les comptes GitHub des trois membres configurés dans `TEAM_USER_*` servent à cibler les mentions. Ajouter d'autres dépôts autorisés par `GitHub__AllowedRepositories__1`, etc. dans l'environnement du service si nécessaire.

La migration D1 crée les livraisons GitHub, les PR suivies et les rappels. Le worker reprend les opérations en attente après redémarrage, actualise l'état via l'API GitHub et modifie le message Discord associé. Une livraison en échec est réessayée au plus cinq fois avec délai croissant ; consulter les logs structurés pour les échecs définitifs. Les rappels sont configurés par `PULL_REQUEST_REMINDER_DELAY_HOURS`, `PULL_REQUEST_REMINDER_INTERVAL_HOURS` et `PULL_REQUEST_MAX_AUTOMATIC_REMINDERS` (48, 48 et 2 par défaut).

Le proxy doit exposer uniquement `/webhooks/github` en HTTPS public et limiter le trafic entrant ; `/internal/*` reste privé. Le webhook rejette les signatures absentes ou invalides et accepte rapidement les livraisons autorisées dans SQLite. Un message PR utilise un marqueur interne pour retrouver un envoi Discord dont l'accusé de réception local a été perdu.

## Jalon D2 : questions des clients IA

Chaque développeur dispose d'un jeton client IA associé à son login GitHub dans `InternalApi__Clients`. Renseigner `AI_CLIENT_0_GITHUB_LOGIN`, `AI_CLIENT_0_TOKEN` (32 caractères minimum) et `DISCORD_AGENT_QUESTIONS_CHANNEL_ID` dans `.env`. Le login doit figurer parmi les trois membres de `TEAM_USER_*`. `AI_QUESTIONS_MAX_PER_HOUR` limite les créations par client (20 par défaut). Ajouter d'autres clients avec les index `1`, `2`, etc. dans l'environnement du service. Les jetons donnent accès aux questions de leur seul propriétaire ; le jeton de service de `/internal/status` n'autorise pas ces routes.

Un agent crée une question par `POST /internal/questions` avec `Authorization: Bearer <jeton client IA>` et un corps JSON comme ci-dessous. Le bot enregistre la question avant de répondre `202`, puis publie le message et le thread dans le canal configuré. Si la question dépasse un message Discord, son contenu intégral est publié en plusieurs parties dans le thread. `GET /internal/questions/{questionId}` renvoie l'état et la réponse validée lorsqu'elle existe.

```json
{
  "idempotency_key": "550e8400-e29b-41d4-a716-446655440000",
  "title": "Choix de conception",
  "question": "Quelle option retenons-nous ?",
  "context": "Résumé de la situation",
  "references": [{ "label": "PR", "url": "https://github.com/owner/repo/pull/123" }]
}
```

Dans le thread Discord, un membre de l'équipe sélectionne un message et utilise la commande contextuelle « Valider comme réponse ». Le bot vérifie son ID Discord, le thread et la question en attente, puis conserve le texte exact du message sélectionné. Une discussion ordinaire ne valide rien. Le traitement différé et les notifications reprennent après redémarrage ; consulter les logs si les cinq tentatives de publication échouent.

## Jalon D3 : alertes GitHub Actions

Accorder à la GitHub App la permission **Actions: Read** et activer l'événement webhook `workflow_run`. Renseigner `DISCORD_CI_ALERTS_CHANNEL_ID` dans `.env` avec l'ID du canal Discord dédié. Le bot accepte uniquement `workflow_run.completed` des dépôts autorisés. Pour un échec, il récupère les noms des jobs de la tentative exacte et publie le dépôt, le workflow, la branche ou PR, le SHA court, le statut et le lien GitHub Actions. Si les noms des jobs sont indisponibles, l'alerte part sans eux. Le bot ne demande ni ne publie les logs des jobs.

SQLite conserve la dernière tentative traitée par dépôt, workflow et branche ou PR. Un succès ordinaire reste silencieux ; un succès après un échec annoncé produit une seule notification de rétablissement. Les livraisons dupliquées, les tentatives antérieures et les événements `cancelled` ne créent pas de fausse transition. Les envois Discord sont repris après redémarrage avec au plus cinq tentatives et un marqueur de déduplication.

## Développement

Prérequis : SDK .NET 10. Les valeurs de [`.env.example`](.env.example) sont nécessaires pour démarrer le bot avec Discord ; ne pas committer le fichier `.env`.

```sh
dotnet tool restore
dotnet restore RustkinsDiscordBot.slnx
dotnet tool run csharpier format .
dotnet build RustkinsDiscordBot.slnx --no-restore
dotnet test RustkinsDiscordBot.slnx --no-build
```

La configuration utilise les variables d'environnement .NET (`Discord__BotToken`, `Team__Users__*`, `InternalApi__ServiceToken`, `InternalApi__Clients__*`, `ConnectionStrings__BotDb`, `GitHub__*`, `PullRequests__*`). Les trois IDs Discord et logins GitHub, l'ID de guild et les IDs des canaux PR, questions et alertes CI sont obligatoires. Chaque jeton contient au moins 32 caractères. Aucune valeur réelle de secret ou d'identité n'est fournie dans le dépôt. Le Gateway NetCord utilise seulement l'intent `Guilds` ; la commande contextuelle reçoit le message ciblé sans lecture générale des threads.

Pour appliquer la migration SQLite avant le démarrage :

```sh
dotnet run --project src/RustkinsDiscordBot.Api --no-launch-profile -- --migrate
```

La connexion SQLite vaut `Data Source=bot.db` en développement. Le processus de service ne modifie pas le schéma : `/health/ready` renvoie 503 tant que la migration n'a pas été appliquée. `/health/live` vérifie seulement le processus. `/internal/status` est un point de contrôle D0 et exige `Authorization: Bearer <InternalApi__ServiceToken>`. OpenAPI et Scalar sont accessibles en environnement de développement.

## Déploiement

Renseigner `.env` à partir de `.env.example`, puis lancer `docker compose up --build -d`. Le service `migrate` applique les migrations avant le démarrage du bot. Le volume nommé `bot-data` conserve SQLite. Le port HTTP n'est publié que sur `127.0.0.1:8080` pour le proxy local. Configurer le proxy pour exposer `/webhooks/github` en HTTPS et pour réserver `/internal/*` au réseau interne/VPN des clients IA. Les canaux Discord sont créés manuellement.

La CI vérifie le formatage CSharpier, le build sans avertissement, les tests, la synchronisation du modèle EF avec la migration, l'application de la migration et la construction Docker. Les logs sont émis en JSON. Sauvegarder le volume SQLite et vérifier périodiquement la restauration avant la mise en service.
