# Architecture du bot

Cette page décrit le socle D0 et les frontières à conserver pendant les jalons D1 à D5 du [cahier des charges](01-cahier-des-charges.md). Un seul processus de bot héberge ASP.NET Core et le Gateway NetCord ; les quatre projets sont des frontières de code, pas quatre services. Ollama est un service local séparé, limité à la génération du rapport IA d'activité.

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
| `RustkinsDiscordBot.Infrastructure` | Connexion SQLite, `DbContext`, migration versionnée | Tables, requêtes EF et clients GitHub/Ollama nécessaires aux cas d'usage |
| `RustkinsDiscordBot.Api` | Hôte, configuration, authentification interne, contrôleurs de santé et de statut, Gateway NetCord | Webhook GitHub, API des clients IA et adaptateurs Discord |

Les dépendances compilées sont `Api -> Application + Infrastructure` et `Application -> Domain`. Infrastructure ne dépendra d'Application que lorsqu'elle implémentera un contrat réellement consommé. Domain ne référence aucun autre projet. Les contrôleurs métier appelleront les cas d'usage d'Application ; seul le contrôleur de santé interroge EF directement, car il s'agit d'une sonde d'exploitation.

## Décisions D0

- La migration D0 ne crée que l'historique EF. Les tables PR, questions et alertes seront créées avec le jalon qui les utilise ; aucun stockage de domaine fictif n'est introduit pour remplir une couche.
- Le mapping des trois développeurs vient de la configuration et est validé au démarrage. `TeamDirectory` le rend disponible aux règles d'autorisation et de mention à venir. Il n'existe pas de seconde source de vérité SQLite pour ce mapping en D0.
- `GET /internal/status` est le contrôle privé de D0. Le schéma d'authentification ASP.NET compare le jeton de service en temps constant et retourne des erreurs Problem Details. L'API métier prévue dans le cahier des charges garde ses chemins `/internal/*` ; un changement incompatible demandera une version explicite du contrat.
- `/health/live` ne sonde pas les services externes. `/health/ready` exige la connexion SQLite et l'application des migrations. Les documents OpenAPI et Scalar ne sont disponibles qu'en développement.
- La commande `--migrate` applique les migrations dans une étape de déploiement séparée. Le démarrage normal ne modifie pas le schéma.
- Le Gateway utilise seulement l'intent `Guilds` en D0. Les autres intents et interactions seront ajoutés avec leurs fonctionnalités.

## D1 — Pull requests

Le contrôleur HTTP valide la signature et convertit l'événement en clé de PR ; il ne décide pas du contenu Discord. `PullRequestCoordinator` dans Application relit la source GitHub, formate l'état à publier et applique les règles de rappel. Les interfaces dont il a besoin vivent dans Application. Infrastructure implémente la lecture GitHub App et le stockage SQLite ; l'adaptateur Discord NetCord est hébergé dans API avec la composition du bot.

Une livraison GitHub est insérée dans SQLite avant la réponse HTTP. Le worker traite les livraisons en attente et les rappels réservés, avec cinq tentatives au maximum. `TrackedPr` garde le message Discord à modifier et les compteurs de rappel ; les webhooks n'effacent pas ces compteurs. Un marqueur dans le message permet de retrouver un envoi réussi avant la persistance de son ID. Les états affichés sont des observations GitHub, sans règle d'approbation propre au bot.

## D2 — Questions des clients IA

Les clients IA utilisent directement les endpoints privés `/internal/questions`. Chaque jeton client est associé en configuration à un login GitHub de l'équipe ; le corps HTTP ne choisit pas l'auteur. L'identité est la clé de portée de l'idempotence et limite la lecture des questions à leur demandeur. Le jeton de service historique reste réservé au contrôle `/internal/status`.

La création écrit la question et sa publication en attente dans SQLite avant de répondre. Le worker publie le message et son thread Discord, puis conserve leurs identifiants ; un marqueur final permet de reprendre un envoi dont l'accusé local a été perdu. Les questions trop longues pour le message principal sont publiées intégralement en plusieurs parties dans le thread, chacune avec un marqueur de reprise. La commande contextuelle « Valider comme réponse » vérifie l'ID Discord du validateur, le thread et le message ciblé. La réponse est figée en transaction avant la mise à jour du message principal et de l'accusé dans le thread. Ces notifications sont réessayées séparément.

## D3 — Alertes GitHub Actions

Le webhook signé ajoute les livraisons `workflow_run.completed` autorisées à SQLite. `WorkflowCoordinator` dans Application lit les noms des jobs échoués sur la tentative concernée, puis `SqliteWorkflowStore` applique la transition d'état et crée la notification à envoyer dans la même transaction. L'ordre `run_number` puis `run_attempt` ignore les doublons et les événements anciens. Un échec non encore envoyé est annulé si le succès arrive avant la publication ; un échec déjà annoncé donne lieu à un seul message de rétablissement. Les conclusions `cancelled` ne modifient pas l'état de succès ou d'échec.

Le worker reprend les livraisons et notifications en attente après redémarrage. Avant d'annuler une alerte opposée encore non confirmée en SQLite, il vérifie son marqueur dans Discord : une alerte déjà visible est marquée comme envoyée, puis la transition produit sa notification de rétablissement ou de nouvel échec. L'adaptateur Discord recherche aussi le marqueur avant l'envoi pour éviter un doublon si l'accusé local a été perdu. Les jobs indisponibles n'empêchent pas l'alerte ; leurs logs ne sont jamais demandés.

## D4 — Monitoring GitHub Actions

`MonitoringWorker` interroge les runners d'organisation explicitement configurés et les jobs des dépôts autorisés. `GitHubMonitoringSource` utilise le jeton d'installation de la GitHub App et ne lit ni logs ni métriques système. `MonitoringCoordinator` réconcilie les marqueurs Discord des notifications non confirmées avant d'appliquer une nouvelle observation. `SqliteInfrastructureStore` enregistre les observations, épisodes et notifications dans une transaction ; le premier `queued` observé fixe le départ du seuil. Une réponse GitHub incomplète ou en erreur n'efface aucun état. L'adaptateur Discord publie uniquement dans le canal infrastructure avec les mentions désactivées.

## D5 — Point d'activité et rapport IA

`ActivityDigestWorker` lit chaque jour les fiches Markdown du dépôt `RustkinsActivity` avec la GitHub App. Le producteur est la CLI RustkinsActivity utilisée par les skills Codex/Claude Code de [RustkinsSkills](https://github.com/Rustkins-Project/RustkinsSkills) ; ce bot est **strictement lecteur** du journal Git publié, sans accès aux brouillons, à la CLI ni au verrou local. `ActivityDigestCoordinator` fige dans SQLite la période, les profils et les fiches retenues, publie d'abord la liste factuelle dans Discord, puis demande le rapport IA. Cette séparation garantit qu'une panne d'Ollama ne bloque pas les faits.

`IActivityDigestSummarizer` isole le fournisseur de génération. L'implémentation livrée appelle un service Ollama local et ne lui transmet que le titre, le statut, l'objectif, la vérification envisagée, les blocages et le résultat déclarés dans les fiches mises à jour pendant la période. Les conversations Discord, les logs GitHub Actions, les fichiers du code source et les données du produit Rustkins restent hors de ce flux. La réponse structurée est contrôlée avant publication ; une rubrique inexploitable utilise un bilan déterministe tiré des mêmes fiches. Le rapport IA et son accusé de publication sont persistés pour rendre la reprise idempotente. La génération peut être désactivée sans désactiver le point d'activité factuel.

Les deux étapes sont des files opérationnelles distinctes dans `/internal/status`. SQLite conserve leur nombre de tentatives, dernière tentative, dernière erreur, prochaine échéance et date de succès. La publication factuelle utilise la dead-letter bornée commune aux effets externes ; la synthèse conserve des retries illimités pour les erreurs temporaires afin qu'une indisponibilité d'Ollama ne la condamne pas prématurément. Une erreur déterministe reste rejouable séparément par l'administrateur.

## Maintenance — rétention et audit

`RetentionWorker` applique chaque jour les durées configurées aux PR fermées, livraisons GitHub terminées, notifications historiques, audits et, si une expiration positive est choisie, aux questions. `SqliteRetentionStore` pousse les dates de coupure dans des requêtes indexées et supprime directement en SQL par lots atomiques de 500 lignes, sans transaction globale ni matérialisation des historiques. Les sous-requêtes corrélées préservent les opérations en attente ainsi que les alertes de runner ou de job encore actives. Les validations de réponse ajoutent un audit minimal ; l'acceptation et la réponse sont enregistrées dans la même transaction. L'audit ne contient aucun texte de question ou de réponse.

## Règle pour les jalons suivants

Un nouveau flux commence par un cas d'usage dans Application, avec ses entrées, sorties et dépendances nécessaires. Domain reçoit ses invariants métier ; Infrastructure implémente les accès SQLite/GitHub/Discord ; API adapte HTTP ou Gateway. Les livraisons GitHub et les publications Discord qui doivent survivre à un redémarrage utiliseront une opération durable enregistrée dans la même transaction que l'état local, avec reprise et déduplication. Les traitements périodiques seront ajoutés lorsqu'un jalon les exige. Les bibliothèques de médiation et de validation seront introduites seulement si les cas d'usage en tirent une valeur concrète.
