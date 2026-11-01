# RustkinsDiscordBot

Bot Discord interne de l'équipe Rustkins, indépendant du produit CI/CD Rustkins. Le [cahier des charges](docs/01-cahier-des-charges.md) définit les jalons D0 à D4 ; l'[architecture](docs/02-architecture.md) décrit les frontières Domain / Application / Infrastructure / API. Ce dépôt implémente actuellement **D0, le socle** : .NET 10, NetCord, SQLite, configuration, API interne authentifiée, Docker et tests. Les notifications GitHub, les questions MCP et les alertes arriveront dans les jalons suivants.

## Développement

Prérequis : SDK .NET 10. Les valeurs de [`.env.example`](.env.example) sont nécessaires pour démarrer le bot avec Discord ; ne pas committer le fichier `.env`.

```sh
dotnet tool restore
dotnet restore RustkinsDiscordBot.slnx
dotnet tool run csharpier format .
dotnet build RustkinsDiscordBot.slnx --no-restore
dotnet test RustkinsDiscordBot.slnx --no-build
```

La configuration D0 utilise les variables d'environnement .NET (`Discord__BotToken`, `Team__Users__*`, `InternalApi__ServiceToken`, `ConnectionStrings__BotDb`). Les trois IDs Discord et logins GitHub sont obligatoires. Le jeton de service doit contenir au moins 32 caractères. Les IDs de guild et de canaux seront nécessaires avec les fonctionnalités correspondantes. Aucune valeur réelle de secret ou d'identité n'est fournie dans le dépôt. Le Gateway NetCord utilise seulement l'intent `Guilds` et ne lit pas le contenu des messages.

Pour appliquer la migration SQLite avant le démarrage :

```sh
dotnet run --project src/RustkinsDiscordBot.Api --no-launch-profile -- --migrate
```

La connexion SQLite vaut `Data Source=bot.db` en développement. Le processus de service ne modifie pas le schéma : `/health/ready` renvoie 503 tant que la migration n'a pas été appliquée. `/health/live` vérifie seulement le processus. `/internal/status` est un point de contrôle D0 et exige `Authorization: Bearer <InternalApi__ServiceToken>` ; les routes métier seront ajoutées avec leurs jalons. OpenAPI et Scalar sont accessibles en environnement de développement.

## Déploiement

Renseigner `.env` à partir de `.env.example`, puis lancer `docker compose up --build -d`. Le service `migrate` applique les migrations avant le démarrage du bot. Le volume nommé `bot-data` conserve SQLite. Le port HTTP n'est publié que sur `127.0.0.1:8080` pour le proxy local. Configurer le proxy pour exposer en HTTPS seulement les routes publiques prévues par les jalons futurs et pour réserver `/internal/*` au réseau MCP/VPN. Les canaux Discord sont créés manuellement.

La CI vérifie le formatage CSharpier, le build sans avertissement, les tests, la synchronisation du modèle EF avec la migration, l'application de la migration et la construction Docker. Les logs sont émis en JSON. Sauvegarder le volume SQLite et vérifier périodiquement la restauration avant la mise en service.
