# Architecture du bot Rust

Le [cahier des charges](01-cahier-des-charges.md) couvre les jalons D0 à D5. Le bot est un paquet Cargo en édition 2024, avec une bibliothèque et un binaire. Un seul processus Tokio héberge le serveur Axum, la connexion Discord et les tâches périodiques. Il utilise sa propre base SQLite. Ollama reste un service local distinct, limité au compte rendu d’activité.

```mermaid
flowchart LR
  Skills["RustkinsSkills"] -->|API privée| HTTP["Axum"]
  GitHub["GitHub App"] -->|Webhook signé| HTTP
  HTTP --> Questions["Questions"]
  HTTP --> Files["Files SQLite"]
  Discord["Discord"] -->|Commande sur message| Gateway["Serenity et Poise"]
  Gateway --> Questions
  Questions --> Files
  Files <--> Workers["Tâches Tokio"]
  Workers -->|Lecture des PR, Actions et fiches| GitHub
  Workers -->|Forums et fils| Discord
  Workers -->|Fiches de la période| Ollama["Ollama local"]
```

## D0 — Processus et dépendances

| Code | Rôle |
|---|---|
| [main.rs](../src/main.rs) | Modes de lancement, écoute HTTP, démarrage des tâches et arrêt coordonné |
| [lib.rs](../src/lib.rs) | État partagé `App`, horloge injectable, contrat `Discord` et classification des erreurs externes |
| [config.rs](../src/config.rs) | Chargement des clés hiérarchiques et de leurs alias, validation des paramètres et des trois identités |
| [storage.rs](../src/storage.rs) et [migrations](../migrations) | Pool SQLx, migrations intégrées au binaire et vérification de leur empreinte |
| [http.rs](../src/http.rs) | Routage, authentification, quotas, santé, état des files et contrat OpenAPI |
| [queue.rs](../src/queue.rs) | Opérations durables, temporisation, rejouabilité et dernier succès par file |
| [discord](../src/discord) | Commande contextuelle, création et recherche de posts, édition, réponses, mentions et limites de taille |
| [github](../src/github) | Client REST GitHub App, réception des webhooks, suivi des PR, workflows et infrastructure |
| [questions](../src/questions.rs) | Idempotence, validation transactionnelle et publication des questions |
| [activity](../src/activity.rs) | Calendrier, lecture des fiches, instantanés, publication et synthèse locale |
| [retention.rs](../src/retention.rs) | Nettoyage périodique des historiques |

Les paramètres et les clients HTTP sont partagés entre les tâches. La correspondance des trois logins GitHub avec les trois identifiants Discord provient de la configuration. SQLite conserve les opérations et les décisions. Le client de questions n’accède à la base que par [l’API privée](03-rustkins-skills-client-integration.md).

### Lancement et santé

1. Le service Compose `migrate` exécute `--migrate` sur une base SQLite dédiée. Une base contenant `__EFMigrationsHistory` est refusée. Le bot Rust part d’un fichier neuf ou d’une sauvegarde du schéma Rust. Il n’importe aucune donnée de la version C#.
2. Le service `bot` ouvre la base sans créer le schéma. `GET /health/live` confirme que le processus répond. `GET /health/ready` renvoie `503` tant que les migrations ne correspondent pas aux versions, empreintes et indicateurs de succès attendus. La sonde `--health-check` interroge cette route sur le port 8080.
3. Une fois la base prête, les tâches démarrent immédiatement puis à intervalle régulier. Le Gateway démarre si `Discord__EnableGateway` est activé. Le service n’attend pas le téléchargement du modèle pour traiter les autres fonctions.
4. À la réception de SIGTERM ou d’une interruption, le processus demande l’arrêt des tâches et du serveur, attend jusqu’à huit secondes et ferme le pool. Les opérations inachevées sont reprises au démarrage suivant.

En développement, `RUSTKINS_ENVIRONMENT=Development` active `/openapi/v1.json` et `/scalar/v1`. Le serveur accepte aussi les anciens noms d’environnement. En exploitation, le proxy expose uniquement le webhook GitHub en HTTPS. Les routes `/internal/*` restent sur le réseau privé.

## Livraison des opérations

Les files sont des lignes de la table `queue`, identifiées par la paire `(name, id)`. Le traitement suppose **une instance du bot et un consommateur par file**. Une échéance indique le premier instant auquel une opération peut être reprise. Le cycle suivant la traite lorsque son tour arrive. Les dates opérationnelles sont des millisecondes UTC. Les états possibles sont `pending`, `completed`, `cancelled` et `failed`.

| Délai entre cycles | Files | Travail |
|---|---|---|
| 30 secondes | `pull-request-deliveries`, `pull-request-reminders` | Mettre à jour les PR et relancer leurs reviewers |
| 10 secondes | `question-publications`, `question-answer-notices` | Publier une question et confirmer une réponse validée |
| 10 secondes | `workflow-deliveries`, `workflow-notifications` | Interpréter une tentative GitHub Actions et notifier la transition |
| 5 minutes par défaut | `infrastructure-notifications` | Observer les runners et les jobs puis traiter les alertes |
| 1 minute | `activity-digest-publications`, `activity-summary-publications` | Programmer le point quotidien et reprendre les dates échues |
| 24 heures | Hors file | Appliquer les durées de rétention |

Pour les sept premières files, le délai de reprise en minutes vaut `min(2^tentatives, 30)` multiplié par un facteur compris entre 0,8 et 1,2. Pour l’activité, il vaut 15 minutes par défaut. Une échéance ultérieure fournie par le client externe prévaut. La cinquième erreur temporaire met l’opération en échec, sauf pour la synthèse dont les erreurs temporaires sont réessayées sans plafond. Une erreur définitive met directement l’opération en échec.

Le jeton de service donne accès à `GET /internal/status`. Pour chaque file, la réponse indique le nombre d’opérations en attente et en échec, l’échéance la plus ancienne et le dernier succès. Les deux files d’activité indiquent également la dernière tentative et son erreur. Après correction, `POST /internal/status/queues/{queue}/requeue` remet en attente les seules opérations en échec de cette file et réinitialise leur compteur. Rejouer sans nouvel échec renvoie `requeued: 0`.

### Reprise côté Discord

Chaque publication porte un marqueur stable dans le titre du post et le message initial. Le bot modifie directement un message connu après vérification du forum parent et réouverture d’un fil archivé. Lorsque l’accusé de réception manque, il recherche le marqueur dans les fils actifs, puis les archives publiques. Il vérifie aussi l’auteur et le suffixe du message initial. Une disparition confirmée autorise la recréation, contrairement à un défaut de permission ou à une lecture interrompue.

Cette recherche réduit le risque de doublon après un arrêt entre l’envoi et l’écriture en base. Les archives sont parcourues jusqu’à une heure avant la date de référence. Dans un fil, la recherche d’une réponse couvre au plus cinq pages de cent messages. Un marqueur effacé ou sorti de la fenêtre peut donc entraîner une seconde publication. Les mentions sont désactivées par défaut. Les seuls destinataires autorisés sont les reviewers associés à des comptes configurés.

## D1 — Pull requests

Le [webhook](../src/github/webhook.rs) refuse les corps de plus de 1 Mio et vérifie la signature HMAC-SHA256 sur les octets reçus. Il contrôle l’UUID de livraison, le type d’événement et le dépôt autorisé. Une livraison de checks peut concerner plusieurs PR. La transaction enregistre une opération par couple livraison et numéro de PR. Le serveur répond `202` pour une nouvelle opération, `200` pour un doublon et `204` pour un événement ignoré.

Le [suivi des PR](../src/github/pull_requests.rs) relit l’état courant, les reviews et les checks de la tête de branche via le jeton d’installation GitHub App. La table `tracked_pr` conserve le fil, le message initial, l’état, les dates et le compteur de rappels. Le premier rappel est dû 48 heures après la création GitHub, les suivants après 48 heures supplémentaires, dans la limite de deux par défaut. Le bot revérifie avant l’envoi que la PR est ouverte, hors brouillon, avec une demande de review individuelle ou d’équipe. Les équipes sont affichées sans mention collective.

## D2 — Questions et validation

Le jeton client détermine le propriétaire. Une transaction inscrit la question et l’opération de publication. La contrainte unique sur `(owner, request_key)` et l’empreinte des données reçues distinguent un nouvel essai du même contenu d’un conflit. Le post initial sert de fil. Si l’aperçu ne suffit pas, la question complète est découpée et chaque partie porte un marqueur indexé.

[Poise](../src/discord/gateway.rs) enregistre « Valider comme réponse » dans le serveur configuré avec le seul intent `GUILDS`. L’inscription est réessayée après deux minutes en cas d’échec. La commande diffère sa réponse éphémère, vérifie le serveur et le fil du message ciblé, puis transmet la sélection au module des questions. La mise à jour conditionnelle d’une question ouverte garantit une seule validation gagnante. La réponse, l’audit et l’avis à envoyer sont écrits ensemble.

**Le lien du message validé est figé au moment de la décision.** Si le post de la question est recréé dans un autre forum, `discord_thread_url` suit le nouveau fil. Le champ `answer.discord_message_url` garde le fil et le message d’origine. Un message supprimé peut devenir inaccessible dans Discord, tandis que son texte validé reste disponible dans l’API.

## D3 — GitHub Actions

Le [traitement des workflows](../src/github/workflow.rs) compare `run_number` puis `run_attempt` pour une même clé dépôt, workflow et référence. Une annulation avance le curseur sans modifier le dernier résultat significatif. Un succès ordinaire reste silencieux. Après un échec annoncé, le premier succès produit une notification de retour au vert. Le bot recherche les noms de jobs de la tentative exacte. Leur indisponibilité n’empêche pas l’envoi et aucun log n’est demandé.

Lorsqu’une transition pourrait annuler une notification en attente, le bot vérifie d’abord si Discord l’a déjà reçue. Le curseur et la décision d’envoi sont ensuite enregistrés en transaction. Une panne résolue avant toute publication ne produit pas de faux retour au vert.

## D4 — Infrastructure GitHub Actions

Le [suivi des épisodes](../src/github/infrastructure.rs) observe les runners d’organisation configurés et les jobs des dépôts autorisés. Deux observations hors ligne déclenchent une alerte par défaut. Le premier état `queued` observé lance un délai de 20 minutes. Le retour en ligne d’un runner est annoncé après alerte. Pour un job, l’annonce de résolution est facultative. Une collecte incomplète ne ferme aucun épisode du dépôt concerné.

## D5 — Point d’activité et rapport local

Le bot lit l’arbre Git et les blobs Markdown publiés dans [RustkinsActivity](https://github.com/Rustkins-Project/RustkinsActivity). Il n’accède ni aux brouillons ni à la CLI des développeurs. Chaque date devient éligible à l’heure locale configurée. Le bot reprend les opérations antérieures persistées sans créer de bilans pour les journées absentes.

Par défaut, la fenêtre va de 9 h la veille incluse à 9 h le jour courant exclue, heure de Paris. Elle peut durer 23 ou 25 heures au changement d’heure. Pour un réglage différent de 24 heures, le bot soustrait une durée réelle. L’instantané `activity_snapshots` fige la période, tous les profils connus, les activités actives et les fiches actualisées dans la fenêtre. Chaque page factuelle est publiée dans son propre post.

Après publication des faits, la synthèse utilise uniquement les fiches actualisées dans la même période. L’initialisation `--provision-ollama-model` appelle `/api/pull` puis vérifie l’empreinte du modèle dans `/api/tags`. Le bot la revérifie avant une génération. Pour chaque profil avec des données, `/api/chat` reçoit le titre, le statut, l’objectif, la vérification envisagée, les blocages et le résultat déclarés. Le budget d’entrée est réparti entre les fiches. Les profils sans mise à jour restent visibles sans appel au modèle.

Une rubrique inexploitable est remplacée par un texte déterministe issu des mêmes faits. Un rapport illisible ou une empreinte incorrecte met la synthèse en échec. La synthèse est stockée avant l’envoi pour éviter une nouvelle génération après une erreur Discord. Si `ACTIVITY_SUMMARY_ENABLED=false`, la publication factuelle continue. Une réactivation permet de traiter les bilans déjà publiés sans synthèse.

## Rétention et audit

Le nettoyage utilise les dates indexées et des lots atomiques de 500 lignes. Il conserve les PR associées à des livraisons en attente, les épisodes d’infrastructure actifs et les questions ayant une publication ou une notification en attente. Une réponse récente protège aussi la question si une expiration est configurée. Les suppressions associées à une PR ou une question utilisent les déclencheurs de la [migration de rétention](../migrations/0005_retention.sql). L’audit enregistre les validations acceptées et refusées sans texte de question ni de réponse.
