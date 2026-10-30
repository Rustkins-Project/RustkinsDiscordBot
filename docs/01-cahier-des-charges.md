# RustkinsDiscordBot — Cahier des charges fonctionnel et technique

> **Statut :** proposition initiale (à valider par l'équipe)  
> **Version du document :** 0.1  
> **Date :** 30 octobre 2026  
> **Dépôt :** `Rustkins-Project/RustkinsDiscordBot`  
> **Public cible :** les trois développeurs du projet Rustkins.

## 1. Objet et périmètre

RustkinsDiscordBot est un **outil interne de collaboration**, totalement distinct du produit CI/CD Rustkins. Il facilite les échanges entre les trois développeurs en centralisant sur Discord les notifications GitHub, les demandes de review, les questions soumises par des agents via RustkinsMCP et certaines alertes sur l'infrastructure **de développement**.

**Sources de vérité :**
- **GitHub** : code, branches, pull requests, reviews et GitHub Actions.
- **Azure Boards** : Work Items, backlog et suivi des tâches (pas GitHub Issues).
- **RustkinsMCP** : interface des agents Codex / Claude Code pour les outils d'équipe.
- **RustkinsDiscordBot** : état technique des notifications, prises en charge de review et questions.
- **Discord** : discussion et actions humaines.

Le bot **n'exécute aucun modèle d'IA**, ne résume pas les conversations et ne reprend pas automatiquement une session agent. Il n'interagit pas avec l'API, le scheduler, les workers, les pipelines ou les bases du produit Rustkins.

## 2. Objectifs

1. Faire apparaître les PR pertinentes sur Discord, avec leur état à jour.
2. Savoir qui prend en charge les reviews, sans remplacer l'approbation GitHub.
3. Permettre aux agents de demander une décision à l'équipe puis de récupérer une réponse explicitement validée.
4. Notifier les échecs et récupérations des workflows **GitHub Actions** utilisés pour développer Rustkins.
5. Signaler certains incidents des runners et services de **développement**, sans surveiller les workers du produit Rustkins.
6. Créer, à la demande d'un humain, un Work Item Azure Boards à partir d'un message ou d'une discussion Discord.
7. Limiter le bruit : une ressource = un message suivi quand c'est pertinent, pas une nouvelle notification à chaque changement.

## 3. Fonctionnalités retenues

### 3.1 PR GitHub — notification et suivi

**PR-01 — Nouvelle pull request**
- Réception d'un événement GitHub `pull_request.opened` depuis les dépôts configurés.
- Publication dans un canal Discord configurable par dépôt (par défaut un canal PR).
- Affichage du dépôt, numéro, titre, auteur, description tronquée, lien, branches source/cible, statut draft et reviewers demandés.
- Une même PR conserve le même message Discord, stocké en base.
- Sur réouverture ou passage de draft à « ready for review », restaurer/mettre à jour le message et le traitement des reviewers.

**PR-02 — Demande de reviewers**
- Priorité aux utilisateurs explicitement demandés par GitHub.
- Correspondance configurable `github_login -> discord_user_id`.
- Les règles par chemins modifiés ou `CODEOWNERS` sont une évolution optionnelle, pas un prérequis du premier jalon.
- Ne pas mentionner l'auteur de la PR ; ne pas inventer de reviewer en l'absence de mapping.
- Ne pas envoyer automatiquement de demandes de review **sur GitHub** : cette fonctionnalité relève seulement de la notification.

**PR-03 — Prise en charge Discord**
- Bouton « Je prends la review » sur le message PR.
- Un membre autorisé peut devenir responsable de la review ; son identité Discord et l'horodatage sont persistés.
- Si la PR est déjà prise en charge, le bot indique qui en est responsable ; pas de remplacement silencieux.
- Option « Libérer la review » pour le responsable ou un administrateur.
- Une prise en charge Discord n'est **pas** une approbation GitHub et ne modifie pas GitHub.

**PR-04 — Suivi**
- Événements pris en compte : `pull_request` (opened, reopened, edited, synchronize, ready_for_review, converted_to_draft, review_requested, review_request_removed, closed), `pull_request_review.submitted` et `pull_request_review.dismissed`.
- Relecture de l'état courant GitHub lorsque nécessaire, puis modification du message Discord existant.
- Statuts affichés distinctement : draft, review attendue, prise en charge, changements demandés, approuvée, fusionnée, fermée sans fusion.
- L'approbation affichée vient des reviews GitHub ; les règles de branche GitHub restent souveraines.
- À la fermeture, arrêt des relances et désactivation des boutons d'action.
- Une nouvelle livraison ou un événement arrivé dans le désordre ne doit pas faire revenir la PR à un état antérieur : recharger l'état GitHub.

**PR-05 — Relances**
- Une tâche planifiée examine les PR ouvertes non finalisées.
- Valeurs initiales **proposées**, configurables : première relance après 24 h sans review, puis au plus une relance toutes les 24 h, maximum deux relances automatiques.
- Si un responsable Discord existe, le mentionner ; sinon, mentionner les reviewers GitHub connus.
- Pas de relance sur les drafts, PR fusionnées/fermées, ni après validation suffisante selon la politique définie.
- Stocker `last_reminded_at` et `reminder_count`, afin de ne pas relancer plusieurs fois après redémarrage.

### 3.2 Questions soumises par les agents via RustkinsMCP

**Q-01 — Création**
- Un agent appelle un outil du MCP, par exemple `ask_team`.
- Le MCP authentifie le développeur, valide les arguments et appelle l'API privée du bot avec son identité d'acteur.
- Le bot crée une question persistante et un message dans un canal Discord dédié, avec un thread de discussion.
- Contenu attendu : titre, question, contexte **explicitement transmis** et références utiles (PR / doc / Work Item).
- Pas de capture automatique des conversations complètes des agents.
- Retour au MCP : `question_id`, `status` et, si disponible, URL Discord.

**Q-02 — Discussion humaine**
- Les trois développeurs peuvent répondre librement dans le thread.
- Le bot n'interprète pas les messages, ne cherche pas de consensus et n'utilise aucune IA.
- Un échange dans le thread ne suffit pas à clore la question.

**Q-03 — Validation d'une réponse**
- Un développeur autorisé sélectionne le **message exact** servant de réponse, via la commande contextuelle Discord « Valider comme réponse ».
- Le bot vérifie qu'il s'agit bien du thread d'une question ouverte et que l'auteur de l'action est autorisé.
- Il enregistre un instantané du contenu sélectionné, le `message_id`, l'auteur de la réponse, le validateur et l'horodatage.
- Le statut devient `answered` ; le message principal est mis à jour et le bot accuse réception dans le thread.
- Si le message n'est pas accessible ou ne contient pas une réponse exploitable, la validation échoue explicitement.
- La sélection d'un message contextuel permet d'éviter, pour ce flux, une lecture automatique de tous les messages du serveur.

**Q-04 — Récupération de décision**
- Un outil MCP, par exemple `get_team_question`, retourne `pending` ou `answered`, ainsi que la réponse enregistrée lorsqu'elle est validée.
- Le MCP peut remettre la réponse à l'agent lors d'un nouvel appel. **La reprise automatique d'une session Codex / Claude Code n'est pas garantie**.
- Une question peut éventuellement être annulée par son auteur via le MCP ou par un administrateur (opération contrôlée et auditée).

**États :** `pending`, `answered`, `cancelled`, avec `publication_pending` comme état technique distinct si Discord est momentanément indisponible.

### 3.3 GitHub Actions — notifications CI

**CI-01 — Workflow échoué**
- Réception de `workflow_run.completed` et examen de la conclusion.
- Pour `failure` (et, selon configuration, `timed_out` / `action_required`), créer une alerte dans le canal CI.
- Contenu : dépôt, workflow, branche/PR, SHA court, URL du run, job(s) échoué(s) et step(s) échouée(s) si disponibles.
- Un extrait **déterministe** des logs peut être inclus si l'accès GitHub est autorisé, que le contenu est limité, et après filtrage des secrets connus.
- Ne pas présenter cet extrait comme un résumé IA ; si les logs sont indisponibles ou ne peuvent pas être diffusés sûrement, montrer le job et le lien vers GitHub.
- Ne pas publier les logs complets dans Discord.

**CI-02 — Retour au vert**
- Conserver le dernier état pertinent par `repository + workflow + branche/PR`.
- Lorsqu'un workflow passe de `failed` à `success`, publier **une seule** notification de rétablissement.
- Une réussite sans échec précédent ne déclenche aucun message.
- Prévoir plusieurs tentatives du même run (rerun) et traiter les événements dans un ordre robuste.

**CI-03 — Anti-spam**
- Éviter les messages de succès ordinaires.
- Dédupliquer les notifications par run / tentative / transition.
- Ne pas considérer un `cancelled` comme une guérison ou un nouvel échec sans configuration explicite.

### 3.4 Alertes d'infrastructure de développement

**INF-01 — Runners GitHub Actions auto-hébergés**
- Suivre uniquement les runners de développement configurés (aucun worker Rustkins).
- Vérification périodique par l'API GitHub, si les droits requis sont disponibles.
- Signaler un runner `offline` après deux vérifications consécutives (proposition) et son retour `online`.
- Stocker le dernier état pour éviter les répétitions.

**INF-02 — Exécutions bloquées**
- Détecter, par vérification périodique, les jobs GitHub Actions restés `queued` au-delà d'un seuil configurable (proposition : 20 minutes).
- Publier une alerte contenant le lien du job ; ne pas affirmer que la cause est le runner tant qu'elle n'est pas connue.
- Une même situation ne déclenche pas des alertes répétées en continu.

**INF-03 — Ressources**
- CPU/RAM/disque ne sont **pas** disponibles via la seule présence du bot Discord ou les webhooks GitHub.
- Une collecte externe (exporter / health endpoint / monitoring) serait indispensable.
- **Hors premier périmètre**, à ajouter seulement si une source de métriques existe.

### 3.5 Discord -> Azure Boards

**ADO-01 — Créer un Work Item depuis un message**
- Commande contextuelle « Créer un Work Item » sur un message Discord ou commande slash dans un thread.
- Ouvrir un formulaire comportant type (`Task`, `Bug`, `User Story` selon le projet Azure), titre et description modifiables.
- Le contenu du message sélectionné et le lien vers la discussion peuvent servir de contexte. Aucune synthèse automatique des échanges.
- Demander une confirmation explicite avant création.
- Créer **un Work Item Azure Boards** via l'API REST Azure DevOps, jamais une GitHub Issue.
- Après succès, répondre avec l'ID et l'URL du Work Item ; enregistrer le lien source Discord -> Work Item.
- Eviter les doublons sur une répétition de la même opération.

**ADO-02 — Contrôle d'accès**
- Création réservée aux trois identités Discord autorisées.
- Organisation, projet, types de work items et champs modifiables limités par configuration.
- Identité de service Azure DevOps à droits minimaux ; journaliser le demandeur Discord.

### 3.6 Fonctionnalités explicitement exclues

- IA ou LLM hébergé dans le bot ; résumé automatique des threads.
- Pilotage ou exécution d'agents depuis Discord.
- Approbation / merge / fermeture de PR **sur GitHub** depuis Discord.
- Exécution, annulation, scheduling ou contrôle des jobs du **produit Rustkins**.
- Gestion de GitHub Issues à la place d'Azure Boards.
- Synchronisation exhaustive des conversations Discord ou des conversations IA.
- Dashboard web, permissions multi-tenant, configuration en libre-service, marketplace de plugins.
- Surveillance des workers / queues / bases du moteur Rustkins.

## 4. Architecture cible

Deux applications existant et évoluant indépendamment :
1. `RustkinsMCP` (existant) : C#/.NET 10, Streamable HTTP `/mcp`, stockage propre, agents locaux.
2. `RustkinsDiscordBot` (nouveau) : C#/.NET 10, bot Discord permanent, endpoint webhook GitHub, API privée MCP et stockage propre.

```mermaid
flowchart TB
  Agents["Codex / Claude Code (3 développeurs)"] <-->|MCP HTTP| MCP["RustkinsMCP"]
  MCP -->|API HTTP privée / questions| Bot["RustkinsDiscordBot"]
  GitHub["GitHub Repos + Actions"] -->|Webhook HMAC| Bot
  Bot <-->|API GitHub| GitHub
  Bot <-->|Gateway + REST| Discord["Serveur Discord équipe"]
  Bot -->|REST création Work Item| Boards["Azure Boards"]
  Bot <--> DB[("SQLite bot")]
  MCP <--> MCPDB[("Base MCP indépendante")]
  Product["Rustkins CI/CD (produit)"]
  GitHub -.->|héberge son code| Product
```

Le diagramme montre une dépendance de **développement** à GitHub ; le bot ne contacte jamais le produit Rustkins.

**Déploiement proposé :** un seul conteneur de bot sur la VM de vos outils internes, qui héberge ASP.NET Core et un `BackgroundService` Discord.Net. Le Gateway reste connecté de manière permanente. Les endpoints HTTP et les traitements planifiés sont hébergés dans le même processus **du bot**, sans nécessiter de microservices supplémentaires.

## 5. Choix techniques proposés

| Domaine | Choix |
|---|---|
| Runtime | .NET 10 |
| Framework HTTP | ASP.NET Core minimal API ou contrôleurs légers |
| Bot | Discord.Net (Gateway, InteractionService, boutons, menus contextuels, modals) |
| Exécution asynchrone | `BackgroundService`, `PeriodicTimer` / services hébergés |
| Persistance | EF Core + SQLite, migrations versionnées |
| GitHub | GitHub App dédiée + webhooks + appels REST (Octokit ou HttpClient) |
| Azure Boards | `HttpClientFactory` + API REST Work Items 7.1 |
| Logs | `ILogger` JSON structurés ; pas de contenus sensibles |
| Tests | xUnit, tests unitaires et intégration SQLite / HTTP simulé |
| Déploiement | Docker Compose, volume SQLite, secrets injectés au runtime |

Pourquoi SQLite : un service unique, trois utilisateurs, faible volume et pas de besoin multi-instance. Si un déploiement multi-réplicas devient nécessaire, la persistance et le traitement de jobs devront être reconsidérés.

**Application GitHub :** préférer une GitHub App **spécifique au bot** pour limiter ses permissions et ne pas coupler sa configuration à celle du MCP existant. Réutiliser une App existante resterait possible avec une analyse des permissions et secrets. Les contrôles des runners d'organisation nécessitent des permissions supplémentaires explicites et peuvent être reportés.

## 6. Intégration MCP <-> Bot (contrat initial)

Les agents n'appellent **jamais directement** Discord. Ils utilisent les outils MCP, lesquels appellent une API interne du bot.

### POST `/internal/questions`

Authentification : identité de service MCP -> Bot + acteur issu de l'authentification MCP, jamais d'une identité librement fournie par l'agent.

```json
{
  "idempotency_key": "uuid",
  "requested_by": "github-login-authentifie",
  "title": "Stratégie d'annulation d'un job",
  "question": "Que doit-il se passer si ... ?",
  "context": "Résumé explicite de la situation",
  "references": [
    {"label": "PR", "url": "https://github.com/owner/repo/pull/123"}
  ]
}
```

Réponse indicative :
```json
{
  "question_id": "uuid",
  "status": "pending",
  "discord_thread_url": null
}
```

L'URL peut être nulle tant que la publication Discord n'a pas abouti ; l'état reste consultable.

### GET `/internal/questions/{questionId}`

```json
{
  "question_id": "uuid",
  "status": "answered",
  "answer": {
    "content": "On retient l'arrêt gracieux avec timeout.",
    "discord_message_url": "https://discord.com/channels/guild/thread/message",
    "answered_by_discord_id": "discord-user-id",
    "validated_by_discord_id": "discord-user-id",
    "validated_at": "2026-10-30T14:00:00Z"
  }
}
```

Quand `pending`, le champ `answer` vaut `null`. Réponses normalisées, erreurs explicites (`401`, `403`, `404`, `409`, `429`, `5xx`). Gestion de l'idempotence lors de la création. La récupération de la réponse ne provoque aucune exécution d'agent.

### Autres routes

- `POST /webhooks/github` : endpoint public **uniquement** pour les événements GitHub autorisés et signés.
- `GET /health/live` : processus en vie.
- `GET /health/ready` : stockage prêt, sans secrets ni exposition de l'état privé.
- L'annulation des questions peut être ajoutée plus tard via endpoint interne explicite.

## 7. Discord — canaux, commandes et identités

**Canaux logiques (IDs configurables ; noms indicatifs uniquement) :**
- `#pull-requests` : une publication suivie par PR.
- `#ai-questions` : une publication + un thread par question MCP.
- `#ci-alerts` : échecs et rétablissements GitHub Actions.
- `#dev-infrastructure` : runners hors ligne et jobs bloqués.

**Interactions :**
- Bouton sur PR : « Je prends la review » / « Libérer la review ».
- Commande contextuelle sur un message du thread question : « Valider comme réponse ».
- Commande contextuelle sur un message : « Créer un Work Item ».
- Commande slash optionnelle : `/workitem create` dans le thread concerné.

**Identités :**
- Allowlist des trois `discord_user_id`.
- Mapping facultatif et administré `discord_user_id <-> github_login` pour les mentions.
- Pas de confiance dans le pseudonyme Discord ou le contenu d'un message comme preuve d'identité.
- Actions sensibles vérifiées côté serveur à chaque interaction.

**Intents Discord :** privilégier les commandes contextuelles, boutons et modals. Le contenu du message ciblé par une commande contextuelle est accessible dans ce cadre ; cela évite d'activer systématiquement l'intent privilégié `MESSAGE_CONTENT`. Si, plus tard, on souhaite analyser automatiquement les messages de tout un thread, il faudra revoir les intents et les règles de confidentialité.

## 8. Modèle de données minimal du bot

Aucune table commune avec RustkinsMCP.

```mermaid
erDiagram
  TEAM_USER ||--o{ REVIEW_CLAIM : claims
  TRACKED_PR ||--o| REVIEW_CLAIM : assigned
  TEAM_USER ||--o{ AGENT_QUESTION : requests
  AGENT_QUESTION ||--o| QUESTION_ANSWER : resolves
  TEAM_USER ||--o{ QUESTION_ANSWER : validates
  TRACKED_PR ||--o{ PR_REMINDER : reminds
  DISCORD_WORKITEM_LINK }o--|| TEAM_USER : created_by
```

| Entité | Champs essentiels / contraintes |
|---|---|
| `TeamUser` | `discord_user_id` unique, `github_login`, actif, rôle interne |
| `TrackedPr` | `repo_id`, `pr_number` (unique ensemble), `discord_channel_id`, `discord_message_id`, statut, dernier SHA, timestamps |
| `ReviewClaim` | `tracked_pr_id` unique si actif, `discord_user_id`, `claimed_at`, `released_at` |
| `PrReminder` | PR, date, destinataires, résultat de l'envoi ; compteur dérivable |
| `AgentQuestion` | `id`, `idempotency_key` + identité appelante uniques, auteur MCP, titre, texte, contexte explicite, statut, `thread_id`, timestamps |
| `QuestionAnswer` | `question_id` unique, `message_id`, snapshot réponse, auteur du message, validateur, `validated_at` |
| `CiWorkflowState` | clé unique dépôt/workflow/ref, dernier état, run/attempt, `last_notified_at` |
| `InfrastructureAlert` | cible/type uniques, statut, première observation, dernière notification |
| `DiscordWorkItemLink` | message/thread source unique selon opération, `azure_work_item_id`, créateur, timestamp |
| `GitHubDelivery` | `X-GitHub-Delivery` unique, type, statut de traitement, horodatage |
| `PendingOperation` | type, référence métier, payload minimal, statut, tentatives, `next_attempt_at`, `last_error` |
| `AuditEvent` | acteur, source, action, résultat, référence, date (sans secrets) |

État durable en SQLite ; transactions pour les prises en charge concurrentes et les validations de réponses. Enregistrer les opérations sortantes avant envoi pour garantir une reprise après redémarrage, avec idempotence autant que possible. Prévoir une **réconciliation** si une publication Discord réussit alors que la confirmation locale est perdue, pour éviter les doublons.

## 9. Traitement des événements et robustesse

1. GitHub livre un webhook. Vérifier `X-Hub-Signature-256` sur le **corps brut**, par comparaison en temps constant.
2. Vérifier les dépôts autorisés, le type d'événement, les tailles et le `X-GitHub-Delivery`.
3. Enregistrer la livraison et un travail à traiter (transaction) ; retourner rapidement une réponse HTTP réussie.
4. Un travailleur interne traite la notification avec retry borné, gestion des limites GitHub/Discord et journal d'échec.
5. Pour les PR, recharger l'état courant depuis GitHub, mettre à jour **le message existant**, puis confirmer l'état.
6. Au redémarrage, reprendre les opérations en attente et vérifier les données techniques persistées.

Pas de RabbitMQ, Kubernetes ou système de queue séparé uniquement pour ce petit bot. Les opérations en attente peuvent être représentées dans SQLite.

## 10. Sécurité et confidentialité

- Endpoint GitHub public uniquement derrière HTTPS ; validation HMAC SHA-256 **obligatoire**.
- API MCP -> bot **privée**, accessible via VPN/réseau interne, protégée par une identité de service dédiée (clé longue et rotative ou mécanisme équivalent).
- Séparer clés du bot Discord, GitHub App, Azure DevOps et authentification interne ; aucun secret dans Git ni dans les logs.
- Restreindre les installations GitHub App aux dépôts nécessaires ; permissions GitHub minimales (PR lecture, Actions lecture, métadonnées, selon besoins).
- Autoriser uniquement les trois Discord IDs configurés pour validation, prise en charge et création Work Item.
- Restreindre le serveur/guild Discord et les canaux ; éviter `@everyone` et mentions arbitraires.
- Limiter les messages, URLs, extraits de logs et textes d'agent ; traiter leur contenu comme **non fiable** ; pas de parse/exec de commandes depuis ces textes.
- Journaliser les actions humaines sans enregistrer tout l'historique des discussions.
- Sauvegarder le fichier SQLite et tester une restauration.
- Les exports de logs GitHub peuvent contenir des valeurs sensibles même après redaction : préférer des métadonnées de step et liens GitHub si doute.

## 11. Configuration minimale

Exemple de clés de configuration (valeurs à renseigner, **pas de vrais secrets dans ce document**) :

```text
Discord__BotToken
Discord__GuildId
Discord__Channels__PullRequests
Discord__Channels__AgentQuestions
Discord__Channels__CiAlerts
Discord__Channels__Infrastructure
Team__Users__0__DiscordId
Team__Users__0__GitHubLogin
GitHub__AppId
GitHub__InstallationId
GitHub__PrivateKeyPath
GitHub__WebhookSecret
GitHub__AllowedRepositories__0
AzureBoards__Organization
AzureBoards__Project
AzureBoards__CredentialSource
InternalApi__ServiceToken
ConnectionStrings__BotDb
Reviews__FirstReminderHours
Reviews__ReminderCooldownHours
Reviews__MaxAutomaticReminders
Monitoring__RunnerPollMinutes
Monitoring__QueuedJobThresholdMinutes
```

Valider la configuration au démarrage et échouer clairement lorsqu'une fonctionnalité activée manque de paramètres. La configuration des canaux et dépôts est explicite.

## 12. Déploiement

- Un conteneur Docker sur la VM de développement interne ; lancement automatique et `restart: unless-stopped`.
- Volume persistant SQLite ; migrations EF Core exécutées au déploiement via étape contrôlée.
- Gateway Discord en connexion sortante.
- Endpoint webhook GitHub routé en HTTPS public via proxy avec limites de taille/rate limit.
- API `/internal/*` accessible seulement depuis RustkinsMCP/VPN ; ne pas l'exposer au même public que le webhook.
- Aucun port public direct pour SQLite, ni exposition d'un endpoint d'administration.
- Logs structurés, healthchecks, sauvegarde et rotation des secrets documentées.

## 13. Tests et critères d'acceptation

### PR
- Une PR ouverte produit exactement un message dans le bon canal.
- Une deuxième livraison identique ne produit aucun doublon.
- Le message est mis à jour sur edit, push, review, merge et close.
- Un bouton de prise en charge ne peut pas attribuer simultanément la PR à deux personnes.
- Un utilisateur hors allowlist ne peut ni prendre ni libérer une review.
- Une approbation Discord n'est jamais considérée comme review GitHub.
- Une PR draft ou fermée ne reçoit pas de relance.
- Les relances suivent les seuils, le cooldown et la limite configurée.

### Questions
- `ask_team` crée une question durable et un thread (éventuellement après retry).
- La même clé d'idempotence pour le même acteur n'ouvre pas un deuxième thread.
- Une réponse non validée ne change pas le statut.
- Seule la commande contextuelle d'un développeur autorisé valide une réponse d'un thread associé.
- Le MCP récupère exactement le message sélectionné et son historique minimal d'attribution.
- Redémarrage du bot : question et décision restent disponibles.

### CI / infra
- Premier échec GitHub Actions : une notification avec workflow + job/step si connus.
- Succès ordinaire : silence ; succès après échec : une notification de rétablissement.
- Répétition/réordonnancement des webhooks : pas de fausse guérison.
- Runner offline confirmé : une alerte ; runner online confirmé : rétablissement.
- Job en attente trop longue : une alerte non répétitive.

### Azure Boards
- Un développeur peut sélectionner un message, compléter un formulaire et créer un Work Item.
- Sans confirmation, aucun Work Item n'est créé.
- Une création répétée ne crée pas deux Work Items.
- L'ID et le lien Azure Boards sont publiés après confirmation du fournisseur.
- Aucune GitHub Issue n'est créée.

### Sécurité / résilience
- Signature GitHub absente/invalide rejetée ; dépôt hors allowlist ignoré/rejeté.
- API interne sans identité valide : `401/403`.
- Reprise après indisponibilité temporaire de Discord ou GitHub, sans pertes silencieuses.
- Aucun secret ni log complet n'apparaît dans les messages ou journaux.
- Le service redémarre et retrouve les états de PR, questions et alertes.
- Tests d'intégration via vrai SQLite temporaire + clients Discord/GitHub/Azure simulés.

## 14. Plan de livraison proposé

Chaque jalon doit être testable et utilisable indépendamment ; il ne correspond pas à une version du **produit** Rustkins.

| Jalon | Résultat livrable |
|---|---|
| **D0 — Socle** | Projet .NET 10, Discord.Net, SQLite, configuration, Docker, API et authentification interne, tests de base |
| **D1 — PR** | Webhooks GitHub signés, messages PR, reviewers, prise en charge, mise à jour, relances |
| **D2 — Questions MCP** | API privée, ajout de deux outils côté RustkinsMCP, threads Discord, validation contextuelle, récupération |
| **D3 — CI** | GitHub Actions failure/recovery, détails de jobs, extrait déterministe limité si sûr |
| **D4 — Azure Boards** | Créer un Work Item depuis Discord avec formulaire et confirmation |
| **D5 — Infrastructure dev** | Runners offline/online, jobs en attente, anti-spam |

**Ordre D4/D5 interchangeable** selon le besoin concret de l'équipe. L'alerte CPU/RAM/disque nécessite une source de métriques externe et n'entre pas automatiquement dans D5.

## 15. Décisions encore ouvertes

À valider avant les développements concernés :
1. **Discord.Net ou DSharpPlus ?** Proposition : Discord.Net.
2. **GitHub App spécifique au bot ou extension d'une app existante ?** Proposition : GitHub App dédiée.
3. **Canaux Discord exacts** et leur mapping par dépôt.
4. **Mappings Discord -> GitHub -> Azure**, identités autorisées, admins.
5. **Critère de review suffisante** et nombre minimal d'approbations exigé par repo (source GitHub prioritaire).
6. **Seuils de relance** et politique éventuelle d'heures silencieuses.
7. **Sources de monitoring** disponibles pour les runners et jobs bloqués.
8. **Gestion des logs GitHub Actions** : proposition prudente : détails job/step en D3, extraits de logs désactivés jusqu'à validation explicite de la politique de diffusion.
9. **Rétention** des questions, des audits et des états clos.
10. **Accès Azure Boards** : organisation, projet, identité de service et types de Work Items autorisés.

Ces choix restent configurables. Ne pas les figer silencieusement dans le code.

## 16. Documentation technique officielle de référence

- Discord — Interactions : https://docs.discord.com/developers/platform/interactions
- Discord — Gateway / Message Content : https://docs.discord.com/developers/events/gateway
- Discord.Net — InteractionService : https://docs.discordnet.dev/guides/int_framework/intro
- GitHub — événements webhook : https://docs.github.com/en/webhooks/webhook-events-and-payloads
- GitHub — validation signatures : https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries
- GitHub — GitHub Actions jobs : https://docs.github.com/en/rest/actions/workflow-jobs
- GitHub — runners self-hosted : https://docs.github.com/en/rest/actions/self-hosted-runners
- Azure Boards — création Work Item : https://learn.microsoft.com/en-us/rest/api/azure/devops/wit/work-items/create?view=azure-devops-rest-7.1
- RustkinsMCP — dépôt : https://github.com/Rustkins-Project/RustkinsMCP

---

**Principe directeur :** ce bot doit faciliter le développement de Rustkins par une petite équipe ; il ne doit jamais devenir une seconde plateforme CI/CD, un moteur d'IA ni une dépendance du produit Rustkins.
