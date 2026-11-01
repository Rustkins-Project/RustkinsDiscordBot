# Architecture du bot

Cette page décrit le socle D0 et les frontières à conserver pendant les jalons D1 à D4 du [cahier des charges](01-cahier-des-charges.md). Un seul processus déployé héberge ASP.NET Core et le Gateway NetCord ; les quatre projets sont des frontières de code, pas quatre services.

```mermaid
flowchart LR
  API[API : HTTP, authentification, NetCord, composition] --> APP[Application : règles et cas d'usage]
  APP --> DOMAIN[Domain : concepts métier]
  API --> INFRA[Infrastructure : EF Core, SQLite, intégrations]
  INFRA -.-> APP
```

| Projet | Responsabilité D0 | Évolution prévue |
|---|---|---|
| `RustkinsDiscordBot.Domain` | Identité d'un membre de l'équipe | États et règles PR/questions/alertes lorsque les cas d'usage arrivent |
| `RustkinsDiscordBot.Application` | Répertoire d'identités validé, indépendant d'ASP.NET et d'EF | Cas d'usage par fonctionnalité ; contrats de persistance et d'intégration consommés par eux |
| `RustkinsDiscordBot.Infrastructure` | Connexion SQLite, `DbContext`, migration versionnée | Tables, requêtes EF et clients GitHub/Discord nécessaires aux cas d'usage |
| `RustkinsDiscordBot.Api` | Hôte, configuration, authentification MCP, contrôleurs de santé et de statut, Gateway NetCord | Webhook GitHub et adaptateurs Discord/MCP |

Les dépendances compilées sont `Api -> Application + Infrastructure` et `Application -> Domain`. Infrastructure ne dépendra d'Application que lorsqu'elle implémentera un contrat réellement consommé. Domain ne référence aucun autre projet. Les contrôleurs métier appelleront les cas d'usage d'Application ; seul le contrôleur de santé interroge EF directement, car il s'agit d'une sonde d'exploitation.

## Décisions D0

- La migration D0 ne crée que l'historique EF. Les tables PR, questions et alertes seront créées avec le jalon qui les utilise ; aucun stockage de domaine fictif n'est introduit pour remplir une couche.
- Le mapping des trois développeurs vient de la configuration et est validé au démarrage. `TeamDirectory` le rend disponible aux règles d'autorisation et de mention à venir. Il n'existe pas de seconde source de vérité SQLite pour ce mapping en D0.
- `GET /internal/status` est le contrôle privé de D0. Le schéma d'authentification ASP.NET compare le jeton de service en temps constant et retourne des erreurs Problem Details. L'API métier prévue dans le cahier des charges garde ses chemins `/internal/*` ; un changement incompatible demandera une version explicite du contrat.
- `/health/live` ne sonde pas les services externes. `/health/ready` exige la connexion SQLite et l'application des migrations. Les documents OpenAPI et Scalar ne sont disponibles qu'en développement.
- La commande `--migrate` applique les migrations dans une étape de déploiement séparée. Le démarrage normal ne modifie pas le schéma.
- Le Gateway utilise seulement l'intent `Guilds` en D0. Les autres intents et interactions seront ajoutés avec leurs fonctionnalités.

## Règle pour les jalons suivants

Un nouveau flux commence par un cas d'usage dans Application, avec ses entrées, sorties et dépendances nécessaires. Domain reçoit ses invariants métier ; Infrastructure implémente les accès SQLite/GitHub/Discord ; API adapte HTTP ou Gateway. Les livraisons GitHub et les publications Discord qui doivent survivre à un redémarrage utiliseront une opération durable enregistrée dans la même transaction que l'état local, avec reprise et déduplication. Les traitements périodiques seront ajoutés lorsqu'un jalon les exige. MediatR, validation de commandes et workers dédiés seront introduits avec ces flux, sans couches vides dans D0.
