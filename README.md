# RustkinsDiscordBot

Bot Discord **interne à l'équipe de développement Rustkins** (3 développeurs), écrit en C# / .NET 10.

> Ce dépôt ne fait **pas** partie du produit CI/CD Rustkins. Le bot accompagne le travail sur GitHub, Azure Boards et RustkinsMCP. Il ne contient aucune IA.

## Documentation

- [Cahier des charges fonctionnel et technique — version v0.2](docs/01-cahier-des-charges.md)

## Périmètre envisagé

- Notifications et suivi **en lecture seule** des Pull Requests GitHub (reviewers, checks, commentaires, reviews et relances à 48 h par défaut).
- Questions remontées par RustkinsMCP, discussion Discord et validation humaine d'une réponse.
- Alertes GitHub Actions en échec et notifications de rétablissement.
- Alertes des runners GitHub Actions utilisés pour le développement.

## Architecture envisagée

- Une application indépendante `.NET 10 / ASP.NET Core`, avec **NetCord**.
- SQLite pour les données et états propres au bot.
- Endpoint GitHub webhook signé et API privée pour les appels RustkinsMCP.
- Déploiement Docker sur la VM interne de l'équipe.

**Statut :** dépôt initialisé avec une spécification validant le périmètre ; aucun code fonctionnel n'est encore implémenté. Canaux, identités, durées de rétention et seuils sont configurables. **Aucune intégration Azure DevOps, aucune action de review depuis Discord et aucun log GitHub Actions publié.**
