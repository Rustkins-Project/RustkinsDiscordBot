# RustkinsDiscordBot — Cahier des charges fonctionnel et technique

> Mise à jour du 15 décembre 2026 pour les trois développeurs de `Rustkins-Project/RustkinsDiscordBot`.
> Le périmètre D0 à D5 est repris en Rust. Les paramètres de déploiement restent à renseigner.

## 1. Objet et périmètre

RustkinsDiscordBot est un **outil interne de collaboration**, totalement distinct du produit CI/CD Rustkins. Il facilite les échanges entre les trois développeurs en centralisant sur Discord les notifications et états de PR GitHub, les questions soumises par des clients IA via une API privée, certaines alertes sur l'infrastructure **de développement** et un point d'activité quotidien accompagné d'un rapport IA.

**Sources de vérité :**
- **GitHub** : code, branches, pull requests, reviews et GitHub Actions.
- **Clients IA** : agents Codex / Claude Code qui appellent directement l'API privée du bot.
- **RustkinsDiscordBot** : état technique des notifications, relances, questions et réponses validées.
- **Discord** : discussion et actions humaines.

Azure Boards reste utilisé par l'équipe, mais **n'est pas intégré au bot Discord** : aucune lecture, écriture ou commande Azure DevOps.

Le bot utilise un modèle d'IA uniquement pour produire le rapport d'activité quotidien à partir des fiches Markdown du dépôt `RustkinsActivity`. Le modèle autorisé est servi localement par Ollama ; aucune conversation Discord, aucun log GitHub Actions et aucune donnée du produit Rustkins ne lui sont transmis. Le bot ne résume pas les conversations, ne reprend pas automatiquement une session agent et n'interagit pas avec l'API, le scheduler, les workers, les pipelines ou les bases du produit Rustkins.

## 2. Objectifs

1. Publier les PR GitHub sur Discord et maintenir à jour leur état : auteur, reviewers demandés, checks, commentaires, reviews, fusion/fermeture.
2. Diriger les développeurs vers GitHub pour toutes les reviews, sans action de review dans Discord.
3. Relancer après un délai configurable les PR ouvertes qui attendent une review.
4. Permettre aux clients IA de demander une décision à l'équipe via l'API privée du bot, puis de récupérer une réponse humaine explicitement validée dans Discord.
5. Notifier uniquement les échecs et retours au vert des workflows **GitHub Actions**, sans publier leurs logs.
6. Signaler les runners GitHub Actions auto-hébergés hors ligne et les jobs GitHub Actions bloqués en attente.
7. Publier chaque jour un point d'activité factuel et un rapport IA par personne à partir des fiches `RustkinsActivity`.
8. Limiter le bruit : un message suivi par PR, déduplication et notifications ciblées.

Aucune interaction du bot avec Azure DevOps ou avec les composants du produit CI/CD Rustkins.

## 3. Fonctionnalités retenues

### 3.1 PR GitHub — notification et suivi (lecture seule)

**PR-01 — Nouvelle pull request**
- Recevoir `pull_request.opened` depuis les dépôts GitHub explicitement configurés.
- Publier un post dans le forum Discord configuré : dépôt, numéro, titre, auteur, description tronquée, lien GitHub, branches, statut draft et reviewers demandés.
- Une PR = un post Discord suivi ; conserver l'ID du fil et celui du message initial en SQLite.
- Une PR réouverte ou passée en « ready for review » réutilise le message existant.

**PR-02 — Reviewers et mentions**
- Lire les reviewers explicitement demandés sur GitHub.
- Correspondance configurable `github_login -> discord_user_id` pour mentionner les bons développeurs.
- Ne jamais ajouter, supprimer ou valider des reviews via Discord ; toutes les opérations restent dans GitHub.
- Pas de système de « prise en charge » ou de boutons PR Discord.

**PR-03 — Mise à jour des statuts**
- Traiter les événements `pull_request` (opened, reopened, edited, synchronize, ready_for_review, converted_to_draft, review_requested, review_request_removed, closed), `pull_request_review`, ainsi que les événements de commentaires et de checks nécessaires.
- Relire l'état actuel sur GitHub avant de modifier le message pour résister aux événements reçus dans le désordre.
- Afficher, quand disponibles : draft / ouvert / fusionné / fermé, checks (success, pending, failed), nombre de commentaires, nombre de reviews et état des approbations / changements demandés.
- Ne pas confondre « nombre d'événements de review » et « nombre de reviewers ayant approuvé ». Le bot peut afficher les deux si les libellés sont explicites.
- Une review GitHub est la seule source de vérité de son état ; aucun critère d'approbation indépendant n'est calculé dans Discord.
- En cas d'événement non couvert (ex. commentaires), une réconciliation périodique facultative peut mettre à jour le message sans créer de doublon.

**PR-04 — Relances**
- Examiner périodiquement les PR ouvertes, non draft et toujours en attente d'une review demandée sur GitHub.
- Premier rappel après **48 h** par défaut ; intervalle entre rappels **48 h** par défaut ; maximum deux rappels automatiques par défaut. Ces trois valeurs sont configurables via variables d'environnement.
- Mentionner uniquement les reviewers demandés avec un mapping Discord, sinon afficher simplement le lien GitHub.
- Pas de relance après fermeture, fusion ou lorsque les reviewers demandés ont terminé leurs reviews.
- Conserver la date du dernier rappel et le nombre de relances dans `tracked_pr.reminded_at` et `tracked_pr.reminders`. Un webhook ne réinitialise pas ces valeurs.
- Pas de plage d'heures silencieuses dans la première version.

### 3.2 Questions soumises par les clients IA via l'API privée

**Q-01 — Création**
- Un client IA appelle `POST /internal/questions` avec son propre jeton d'accès configuré.
- Le bot déduit l'identité du développeur depuis le jeton ; le client ne choisit pas librement l'auteur de la question.
- Le bot enregistre la question avant de répondre, puis crée un post dans un forum Discord dédié ; le post est le fil de discussion.
- Contenu attendu : titre, question, contexte **explicitement transmis** et références utiles (PR / doc / Work Item).
- Pas de capture automatique des conversations complètes des agents.
- Retour au client : `question_id`, `status` et, si disponible, URL Discord.

**Q-02 — Discussion humaine**
- Les trois développeurs peuvent répondre librement dans le thread.
- Le bot n'interprète pas les messages, ne cherche pas de consensus et n'utilise aucune IA.
- Un échange dans le thread ne suffit pas à clore la question.

**Q-03 — Validation d'une réponse**
- Un développeur autorisé sélectionne le **message exact** servant de réponse, via la commande contextuelle Discord « Valider comme réponse ».
- Le bot vérifie qu'il s'agit bien du thread d'une question ouverte et que l'auteur de l'action est autorisé.
- Il conserve le texte exact du message, son lien Discord avec les identifiants du serveur, du fil et du message, l'auteur, le validateur et l'horodatage. Le lien est figé au moment de la validation, même si le post de la question est ensuite recréé dans un autre forum.
- Le statut devient `answered` ; le message principal est mis à jour et le bot accuse réception dans le thread.
- Si le message n'est pas accessible ou ne contient pas une réponse exploitable, la validation échoue explicitement.
- La sélection d'un message contextuel permet d'éviter, pour ce flux, une lecture automatique de tous les messages du serveur.

**Q-04 — Récupération de décision**
- `GET /internal/questions/{questionId}` retourne `pending` ou `answered`, ainsi que la réponse enregistrée lorsqu'elle est validée.
- Le client peut remettre la réponse à l'agent lors d'un nouvel appel. **La reprise automatique d'une session Codex / Claude Code n'est pas garantie**.
- Une question peut éventuellement être annulée par son auteur via une future route explicite ou par un administrateur (opération contrôlée et auditée).

**États D2 :** `pending` et `answered`. La publication et la notification Discord ont des états techniques distincts et des tentatives bornées. `cancelled` est réservé à une future route d'annulation.

### 3.3 GitHub Actions — notifications CI

**CI-01 — Workflow échoué**
- Consommer `workflow_run.completed` et examiner la conclusion.
- Notifier le passage à `failure`. Les conclusions `timed_out` et `action_required` ne provoquent pas d’alerte de workflow.
- Message : dépôt, nom du workflow, branche/PR, SHA court, statut, noms des jobs échoués si disponibles et lien GitHub Actions.
- **Aucun log GitHub Actions dans Discord**, ni complet ni extrait ; pas d'analyse IA.

**CI-02 — Retour au vert**
- Mémoriser le dernier état par dépôt + workflow + branche/PR.
- Émettre une seule notification de récupération lors du passage de `failure` à `success` après un échec annoncé.
- Ne pas notifier les succès ordinaires, sans échec antérieur.
- Traiter correctement les reruns, tentatives et arrivées désordonnées.

**CI-03 — Anti-spam**
- Dédupliquer les notifications par run/tentative/transition.
- Un `cancelled` n'est ni une guérison ni un nouvel échec, sauf choix explicite ultérieur.

### 3.4 Alertes d'infrastructure de développement (GitHub uniquement)

**INF-01 — Runners GitHub Actions auto-hébergés**
- Suivre seulement les runners GitHub Actions configurés pour l'équipe (aucun worker du produit Rustkins).
- Vérifier leur statut `online` / `offline` avec l'API GitHub, selon les permissions accordées.
- Alerter après deux observations consécutives `offline` par défaut, puis sur retour `online`.
- Enregistrer les transitions en SQLite pour éviter les notifications répétitives.

**INF-02 — Jobs GitHub Actions bloqués**
- Repérer les jobs `queued` dépassant un seuil configurable de **20 minutes** par défaut, à compter de la première observation.
- Inclure le nom et le lien du job GitHub Actions, sans présumer que le runner est nécessairement responsable.
- Alerter une seule fois par épisode de blocage, puis signaler la résolution si cette option est activée.

**INF-03 — Exclusions**
- Aucune surveillance CPU, RAM, disque, RabbitMQ ou d'autres composants hors GitHub.
- Aucune surveillance des services ou workers du produit CI/CD Rustkins.

### 3.5 Point d'activité quotidien et rapport IA

**ACT-01 — Publication factuelle**
- Lire les fiches Markdown du dépôt `RustkinsActivity` avec la GitHub App et les regrouper par profil.
- Publier chaque jour dans le canal Discord configuré les activités encore actives et celles mises à jour pendant la période du rapport.
- Utiliser par défaut la période de 09:00 la veille à 09:00 le jour courant dans le fuseau `Europe/Paris` ; horaire, fuseau, dépôt, branche et fenêtre sont configurables.
- La borne de début est incluse et la borne de fin exclue. Avec le réglage de 24 heures, conserver les heures locales aux changements d’heure. Pour toute autre durée, soustraire la durée réelle.
- Figer dans SQLite le contenu du point et ses profils avant l'envoi. Publier chaque page dans un post du forum d’activité et conserver l’état d’avancement pour la reprise.

**ACT-02 — Rapport IA**
- Publier après la liste factuelle un **rapport IA** de la même période, avec pour chaque personne quatre rubriques : travaux terminés, travaux en cours, blocages et points de vigilance.
- Utiliser uniquement un modèle servi par l'instance Ollama locale. Le modèle par défaut est `qwen3:4b`. Vérifier son empreinte SHA-256 lors du provisionnement et avant toute synthèse avec données.
- Transmettre au modèle seulement le titre, le statut et les rubriques utiles des fiches mises à jour pendant la période : objectif, vérification envisagée, blocages et résultat déclaré.
- Ne collecter aucune autre source pour le modèle : ni conversations Discord, ni questions des clients IA, ni logs GitHub Actions, ni fichiers du code source, ni données du produit Rustkins.
- Traiter les fiches comme des données non fiables, borner l'entrée et la sortie, exiger une réponse structurée et remplacer toute rubrique inexploitable par un bilan déterministe tiré des mêmes fiches.

**ACT-03 — Disponibilité et reprise**
- Publier la liste factuelle indépendamment d'Ollama ; une panne du modèle ne doit pas empêcher les faits d'être visibles.
- Persister pour les publications factuelle et synthétique la dernière tentative, la dernière erreur, la prochaine échéance et la date de succès, puis les exposer dans le statut interne.
- Réessayer le rapport IA selon le délai configuré et persister son contenu et son état de publication pour une reprise idempotente ; ne pas limiter le nombre de retries des erreurs temporaires de synthèse.
- Permettre à un administrateur de rejouer séparément une publication factuelle ou synthétique en échec après correction de sa cause.
- Permettre de désactiver la génération IA sans désactiver le point d'activité factuel.
- Le rapport IA est une synthèse informative des déclarations de l'équipe ; il ne déclenche aucune action et ne remplace pas les sources GitHub ou les fiches d'activité.

### 3.6 Fonctionnalités explicitement exclues

- **Toute intégration Azure DevOps** : aucune création de Work Item, lecture, commande ou authentification Azure depuis Discord.
- Toute action de review GitHub dans Discord : pas de prise en charge, approbation, demande de modifications, merge ou fermeture de PR.
- IA généraliste ou distante ; tout usage LLM autre que le rapport d'activité local explicitement décrit en 3.5, notamment le résumé automatique des threads.
- Pilotage ou exécution d'agents depuis Discord.
- Publication des logs GitHub Actions dans Discord.
- Contrôle d'exécutions ou de workers du **produit Rustkins**.
- Création d'issues GitHub depuis Discord.
- Synchronisation exhaustive des conversations Discord ou des conversations IA.
- Dashboard web, multi-tenant, configuration en libre-service, marketplace de plugins.
- Monitoring hors GitHub, en particulier mesures CPU/RAM/disque.

## 4. Architecture

Le bot et les clients IA évoluent indépendamment. `RustkinsDiscordBot` est un service Rust permanent avec webhook GitHub, API privée et stockage propre. Ollama est un service local séparé, réservé au rapport d'activité. Le [document d'architecture](02-architecture.md) décrit les modules, leur fréquence d'exécution et les mécanismes de reprise.

```mermaid
flowchart TB
  Agents["Codex / Claude Code (3 développeurs)"] -->|API HTTP privée / questions| Bot["RustkinsDiscordBot"]
  GitHub["GitHub Repos + Actions"] -->|Webhook HMAC| Bot
  Bot <-->|API GitHub| GitHub
  Bot <-->|Gateway + REST| Discord["Serveur Discord équipe"]
  Bot <--> DB[("SQLite bot")]
  Activities["Dépôt RustkinsActivity"] -->|fiches Markdown via GitHub App| Bot
  Bot -->|fiches de la période| Ollama["Ollama local"]
  Ollama -->|rapport IA structuré| Bot
  Product["Rustkins CI/CD (produit)"]
  GitHub -.->|héberge son code| Product
```

Le diagramme montre une dépendance de **développement** à GitHub ; le bot ne contacte jamais le produit Rustkins.

Un conteneur héberge le bot sur la VM des outils internes. Le serveur HTTP, la connexion au Gateway Discord et les tâches périodiques partagent le même processus Tokio. Ollama reste accessible sur le réseau interne.

## 5. Choix techniques

| Domaine | Choix |
|---|---|
| Langage et organisation | Rust, édition 2024, un paquet Cargo modulaire |
| API HTTP | Axum, Serde et documentation OpenAPI avec Utoipa et Scalar en développement |
| Discord | Serenity pour le Gateway et REST, Poise pour la commande contextuelle |
| Exécution asynchrone | Tokio, tâches périodiques et arrêt coordonné |
| Persistance | SQLite et SQLx, migrations SQL versionnées |
| GitHub | GitHub App dédiée, webhooks signés et appels REST avec Reqwest |
| Rapport IA | Client Reqwest vers Ollama local, modèle `qwen3:4b` par défaut |
| Journaux | Événements JSON structurés avec `tracing`, sans contenu sensible |
| Tests | Cargo, SQLite temporaire, routes Axum, HTTP simulé avec Wiremock et adaptateur Discord de test |
| Déploiement | Docker Compose, volume SQLite, secrets injectés au runtime |

Pourquoi SQLite : un service unique, trois utilisateurs, faible volume et pas de besoin multi-instance. Si un déploiement multi-réplicas devient nécessaire, la persistance et le traitement de jobs devront être reconsidérés.

**Application GitHub :** créer une **GitHub App dédiée au bot**. Restreindre l'installation aux dépôts nécessaires, aux droits de lecture (PR, reviews, checks, GitHub Actions, métadonnées et commentaires si activés) et aux webhooks utiles. Les contrôles des runners d'organisation peuvent nécessiter des permissions complémentaires explicites.

## 6. API privée des clients IA

Les agents n'appellent **jamais directement** Discord. Ils appellent une API interne du bot avec un jeton propre à leur développeur. Le bot résout l'identité et limite la lecture des questions à leur auteur.

### POST `/internal/questions`

Authentification : jeton client IA associé en configuration à un login GitHub de l'équipe. Le jeton de service utilisé pour `/internal/status` ne permet pas de créer des questions.

```json
{
  "idempotency_key": "550e8400-e29b-41d4-a716-446655440000",
  "title": "Stratégie d'annulation d'un job",
  "question": "Que doit-il se passer si ... ?",
  "context": "Résumé explicite de la situation",
  "references": [
    {"label": "PR", "url": "https://github.com/owner/repo/pull/123"}
  ]
}
```

Le serveur renvoie `202 Accepted` après enregistrement de la question et de l’opération de publication.
```json
{
  "question_id": "cbcd14fc-f724-4f4f-b204-0f37745d9686",
  "status": "pending",
  "publication_status": "pending",
  "discord_thread_url": null,
  "answer": null
}
```

Le champ `publication_status` vaut `pending`, `published` ou `failed`. L'URL peut être nulle tant que la publication Discord n'a pas abouti. Le [contrat client](03-rustkins-skills-client-integration.md) détaille les limites, les reprises et les erreurs.

### GET `/internal/questions/{questionId}`

```json
{
  "question_id": "cbcd14fc-f724-4f4f-b204-0f37745d9686",
  "status": "answered",
  "publication_status": "published",
  "discord_thread_url": "https://discord.com/channels/100/200",
  "answer": {
    "content": "On retient l'arrêt gracieux avec timeout.",
    "discord_message_url": "https://discord.com/channels/100/200/300",
    "answered_by_discord_id": "400",
    "validated_by_discord_id": "500",
    "validated_at": "2026-10-30T14:00:00+00:00"
  }
}
```

Quand `pending`, le champ `answer` vaut `null`. Réponses normalisées, erreurs explicites (`401`, `403`, `404`, `409`, `429`, `5xx`). Gestion de l'idempotence lors de la création. La récupération de la réponse ne provoque aucune exécution d'agent.

### Autres routes

- `POST /webhooks/github` : endpoint public **uniquement** pour les événements GitHub autorisés et signés.
- `GET /health/live` : processus en vie.
- `GET /health/ready` : stockage prêt, sans secrets ni exposition de l'état privé.
- Le jeton de service donne accès à `GET /internal/status` et à `POST /internal/status/queues/{queue}/requeue`. Le premier affiche les neuf files durables et le second relance les opérations en échec de la file demandée.
- Aucune route d'annulation des questions n'est disponible.

## 7. Discord — canaux, interactions et identités

**Forums créés manuellement**, IDs renseignés par configuration (noms indicatifs) :
- `#pull-requests` : posts de PR et rappels.
- `#ai-questions` : un post par question d'un client IA, directement utilisable comme fil de discussion.
- `#ci-alerts` : posts d'échec et de récupération GitHub Actions.
- `#dev-infrastructure` : posts de runners hors ligne et de jobs GitHub Actions bloqués.
- `#activities` : posts du point d'activité factuel et du rapport IA quotidien.

**Interactions Discord :**
- Une seule interaction métier : commande contextuelle sur un message du thread de question « Valider comme réponse ».
- Aucun bouton de review PR, aucune commande de création de Work Item et aucun pilotage d'agent.

**Identités :**
- Allowlist des trois `discord_user_id` autorisés pour les validations.
- Mapping configurable `github_login <-> discord_user_id` pour les mentions des reviewers.
- **Aucun mapping Azure DevOps**.
- Aucun utilisateur déterminé uniquement par pseudonyme/nom affiché ; vérifier l'ID réel à chaque action.

Le Gateway utilise uniquement l’intent `GUILDS`. La commande contextuelle reçoit le message ciblé. Le bot n’active pas l’intent privilégié `MESSAGE_CONTENT` et ne synthétise aucune conversation.

## 8. Modèle de données minimal du bot

La base SQLite appartient au bot. Les clients IA passent exclusivement par l’API privée. Les trois membres, leurs logins et leurs identifiants Discord sont définis par configuration. Les [migrations SQL](../migrations) définissent les tables ci-dessous.

| Table | Données et contraintes |
|---|---|
| `queue` | Paire unique nom de file et identifiant, contenu de l’opération, état, échéance, tentatives, erreur et fin de traitement |
| `checkpoints` | Dernier succès par file |
| `tracked_pr` | Paire unique dépôt et numéro, fil, message initial, état GitHub, dates et compteur de rappels |
| `questions` | UUID de la question, paire unique propriétaire et clé d’idempotence, empreinte de la demande, contenu, références, localisation du post, texte et lien de la réponse, auteur, validateur et date |
| `workflow_cursor` | Dernière tentative et dernière conclusion significative par dépôt, workflow et référence |
| `infra_episode` | Cible, épisode, état, première observation, compteur et lien |
| `audit` | Acteur, action, résultat, référence et date de validation, sans texte du message |
| `activity_snapshots` | Date du rapport, instantané des fiches, profils et période, synthèse générée |

État durable en SQLite et transactions pour les validations concurrentes. Enregistrer les opérations sortantes et prévoir une réconciliation lorsqu'un message Discord a été envoyé mais que sa confirmation locale a été perdue.

## 9. Traitement des événements et robustesse

1. GitHub livre un webhook. Vérifier `X-Hub-Signature-256` sur le **corps brut**, par comparaison en temps constant.
2. Vérifier les dépôts autorisés, le type d'événement, les tailles et le `X-GitHub-Delivery`.
3. Enregistrer la livraison et un travail à traiter (transaction) ; retourner rapidement une réponse HTTP réussie.
4. Un travailleur interne traite la notification avec retry borné, gestion des limites GitHub/Discord et journal d'échec.
5. Pour les PR, recharger l'état courant depuis GitHub, mettre à jour **le message existant**, puis confirmer l'état.
6. Au redémarrage, reprendre les opérations en attente et vérifier les données techniques persistées.

Les neuf files persistantes partagent la base SQLite. Une seule instance consomme ces files. L’envoi et l’écriture de l’accusé en base restent deux opérations distinctes. Les marqueurs Discord permettent de retrouver un envoi interrompu dans la limite de la [fenêtre de recherche](02-architecture.md#reprise-côté-discord).

## 10. Sécurité et confidentialité

- Endpoint GitHub public uniquement derrière HTTPS ; validation HMAC SHA-256 **obligatoire**.
- API des clients IA **privée**, accessible via VPN/réseau interne, protégée par un jeton distinct pour chaque développeur.
- Séparer clés du bot Discord, GitHub App et authentification interne ; aucun secret dans Git ni dans les logs.
- Restreindre les installations GitHub App aux dépôts nécessaires ; permissions GitHub minimales (PR lecture, Actions lecture, métadonnées, selon besoins).
- Autoriser uniquement les trois Discord IDs configurés à valider les réponses des questions.
- Restreindre le serveur/guild Discord et les canaux ; éviter `@everyone` et mentions arbitraires.
- Limiter les messages, URLs et textes d'agent ; traiter leur contenu comme **non fiable** ; pas de parse/exec de commandes depuis ces textes.
- Journaliser les actions humaines sans enregistrer tout l'historique des discussions.
- Sauvegarder le fichier SQLite et tester une restauration.
- Ne jamais récupérer ni publier de logs GitHub Actions pour les notifications Discord.
- Garder Ollama sur le réseau interne et ne lui transmettre que les champs autorisés des fiches d'activité de la période.
- Considérer le rapport IA comme informatif : aucune commande, transition métier ou décision automatique ne dépend de son contenu.

## 11. Configuration minimale

Les noms hiérarchiques ci-dessous et leurs alias de [`.env.example`](../.env.example) sont reconnus par le [chargeur de configuration](../src/config.rs). En cas de doublon, le nom hiérarchique prévaut. Répéter les clés de membre pour les indices 0, 1 et 2, et les clés de client IA ou de dépôt pour chaque entrée supplémentaire. Les forums sont créés manuellement.

```text
Discord__BotToken
Discord__GuildId
Discord__EnableGateway=true
Discord__Channels__PullRequests
Discord__Channels__AgentQuestions
Discord__Channels__CiAlerts
Discord__Channels__Infrastructure
Discord__Channels__Activities
Team__Users__0__DiscordId
Team__Users__0__GitHubLogin
GitHub__AppId
GitHub__InstallationId
GitHub__PrivateKeyPath
GitHub__WebhookSecret
GitHub__AllowedRepositories__0
InternalApi__ServiceToken
InternalApi__Clients__0__GitHubLogin
InternalApi__Clients__0__Token
InternalApi__MaxQuestionsPerHour=20
ConnectionStrings__BotDb
PullRequests__ReminderDelayHours=48
PullRequests__ReminderIntervalHours=48
PullRequests__MaxAutomaticReminders=2
Monitoring__RunnerPollMinutes=5
Monitoring__RunnerOfflineConsecutiveChecks=2
Monitoring__QueuedJobThresholdMinutes=20
Monitoring__NotifyQueuedJobResolution=false
ActivityDigest__Repository=Rustkins-Project/RustkinsActivity
ActivityDigest__Branch=main
ActivityDigest__Hour=9
ActivityDigest__Minute=0
ActivityDigest__TimeZoneId=Europe/Paris
ActivityDigest__RecentHours=24
ActivityDigest__RetryMinutes=15
ActivitySummary__Enabled=true
ActivitySummary__Provider=ollama
ActivitySummary__MaxInputCharacters=16000
ActivitySummary__Ollama__BaseAddress=http://ollama:11434/
ActivitySummary__Ollama__Model=qwen3:4b
ActivitySummary__Ollama__ExpectedDigest
ActivitySummary__Ollama__TimeoutSeconds=360
ActivitySummary__Ollama__MaxOutputTokens=1200
Retention__ClosedPrDays=90
Retention__WebhookDeliveryDays=7
Retention__NotificationHistoryDays=30
Retention__AuditDays=90
Retention__QuestionsDays=0
```

Pour surveiller un runner, ajouter les paires `Monitoring__Runners__0__Organization` et `Monitoring__Runners__0__Id`, puis incrémenter l’indice pour les suivants. L’absence de runner configuré laisse la surveillance des jobs active.

`Retention__QuestionsDays=0` signifie **conservation sans expiration automatique** des questions et réponses validées. Si une durée positive est configurée, conserver les réponses récentes et les questions dont la publication ou la notification reste en attente. Les bilans d’activité ne font l’objet d’aucune purge automatique.

Valider les paramètres au démarrage. Ne pas afficher de secrets dans les journaux. Les identifiants de Discord et des repos sont définis au déploiement, sans UI de configuration.

## 12. Déploiement

- Un conteneur de bot et un service Ollama sur la VM de développement interne ; lancement automatique et `restart: unless-stopped`.
- Utiliser un volume persistant SQLite dédié à la version Rust. Le service Compose `migrate` exécute `--migrate` avant le démarrage du bot. Une ancienne base Entity Framework est refusée et doit être conservée séparément.
- Gateway Discord en connexion sortante.
- Endpoint webhook GitHub routé en HTTPS public via proxy avec limites de taille/rate limit.
- API `/internal/*` accessible seulement depuis le réseau interne/VPN ; ne pas l'exposer au même public que le webhook.
- Aucun port public direct pour SQLite, ni exposition d'un endpoint d'administration.
- Logs structurés, healthchecks, sauvegarde et rotation des secrets documentées.
- Ollama n'est pas exposé publiquement ; son modèle est téléchargé dans un volume dédié et le bot reste capable de publier le point factuel lorsqu'Ollama est indisponible.

## 13. Tests et critères d'acceptation

### PR GitHub
- Une PR ouverte produit un seul post dans le forum configuré.
- Une deuxième livraison identique ne produit aucun doublon.
- Le message est mis à jour après changement de titre, push, review, check, commentaire, merge et fermeture.
- Les reviews, checks et commentaires proviennent des données GitHub et sont correctement libellés.
- Aucun bouton ni commande ne permet de prendre en charge ou d'approuver une PR depuis Discord.
- Une PR draft ou fermée ne reçoit pas de relance.
- Les rappels utilisent les valeurs d'environnement, par défaut 48 h / 48 h / 2 rappels.

### Questions des clients IA
- `POST /internal/questions` crée une question durable et un thread Discord, avec retry en cas de panne.
- Même clé d'idempotence / même acteur = pas de duplication.
- Une discussion libre dans le thread n'est jamais une décision validée.
- Seule une commande contextuelle autorisée valide le contenu d'un message précis.
- Deux validations simultanées produisent une seule réponse. La modification du texte original ou le déplacement de la question vers un nouveau forum n'altèrent ni la réponse validée ni son lien d'origine.
- `GET /internal/questions/{questionId}` retourne `pending` ou la réponse validée exacte au demandeur.
- Redémarrage : la question et sa décision restent disponibles.

### GitHub Actions et infrastructure
- Premier échec : notification avec workflow, job et lien, **sans aucun log**.
- Succès ordinaire : silence ; succès après échec : une seule notification de récupération.
- Webhooks dupliqués ou désordonnés : pas de faux changements d'état.
- Runner offline confirmé : alerte ; retour online : message de rétablissement.
- Job GitHub Actions en attente trop longtemps : une alerte non répétitive.
- Pas d'alerte CPU, RAM ou service hors GitHub.

### Point d'activité et rapport IA
- Le point quotidien publie d'abord la liste factuelle des activités attendues, sans dépendre d'Ollama.
- Le compte rendu suivant utilise la synthèse IA et couvre exactement la même période, sans imposer de mention technique dans son libellé Discord.
- Seules les fiches mises à jour pendant la période alimentent le modèle ; aucune conversation Discord ni aucun log GitHub Actions n'est envoyé.
- Chaque profil apparaît avec les quatre rubriques attendues, y compris lorsqu'aucune fiche n'a été mise à jour.
- Une rubrique IA invalide utilise le bilan déterministe ; une indisponibilité d'Ollama déclenche un retry sans dupliquer la liste factuelle.
- `ActivitySummary__Enabled=false` supprime les appels IA tout en conservant la publication factuelle.

### Sécurité, configuration et maintenance
- Signature GitHub absente/invalide rejetée ; dépôt hors allowlist ignoré/rejeté.
- API interne sans authentification valide : `401/403`.
- Validation de question refusée à tout Discord ID hors allowlist.
- Aucun secret ni log GitHub Actions publié dans Discord ou les journaux du bot.
- Les durées de rétention configurées sont respectées, sans suppression des questions si `Retention__QuestionsDays=0`.
- Les purges utilisent des dates indexées et des suppressions SQL bornées, sans matérialiser les historiques complets dans le processus.
- Aucune connexion ou permission Azure DevOps n'est nécessaire pour démarrer le bot.
- Tests d'intégration avec SQLite temporaire et clients Discord/GitHub simulés.

## 14. Jalons livrés

Les jalons D0 à D5 sont implémentés. Chacun est testable indépendamment et ne correspond pas à une version du produit Rustkins.

| Jalon | Résultat livré |
|---|---|
| **D0 — Socle** | Rust, Tokio, Axum, Serenity, Poise, SQLx et SQLite, configuration, Docker, API interne authentifiée, tests |
| **D1 — PR** | GitHub App dédiée, webhooks signés, messages PR, reviewers, checks/commentaires/reviews, relances |
| **D2 — Questions des clients IA** | API privée appelée directement par les agents, threads Discord, validation contextuelle, restitution |
| **D3 — CI** | Échec/rétablissement GitHub Actions, noms de jobs et liens ; aucun log |
| **D4 — Monitoring GitHub** | Runners offline/online et jobs en attente, seuils configurables, déduplication |
| **D5 — Rapport d'activité** | Point factuel quotidien, rapport IA local Ollama, reprise idempotente et mode sans IA |

Il n'y a **pas** de jalon Azure Boards, ni de suivi d'infrastructure extérieur à GitHub. D5 est un outil de compte rendu interne et n'étend pas le produit Rustkins.

## 15. Décisions actées et paramètres de déploiement

**Choix actés :**
1. Un paquet Cargo en Rust, avec Tokio, Axum, Serenity, Poise et SQLx.
2. Une **GitHub App propre au bot** pour lire les dépôts et recevoir les webhooks.
3. Canaux Forum Discord créés manuellement, sans tag obligatoire ; ID de chaque forum en configuration.
4. Mapping **Discord <-> GitHub** uniquement ; aucune identité Azure DevOps dans le bot.
5. PR GitHub **en lecture seule** : statuts, checks, reviews, commentaires, lien ; pas de bouton de prise en charge ni d'approbation.
6. Rappels par défaut après **48 heures**, paramètres par variables d'environnement ; pas de gestion d'heures silencieuses au départ.
7. Monitoring limité à **GitHub Actions**, aux runners et aux jobs en attente.
8. **Zéro log GitHub Actions dans Discord**.
9. Rétention configurable par variables d'environnement ; conservation indéfinie des questions/réponses par défaut.
10. **Zéro intégration Azure DevOps** : pas de création de Work Items depuis Discord.
11. Rapport IA d'activité accepté avec Ollama local ; seules les fiches `RustkinsActivity` de la période sont autorisées en entrée et la publication factuelle reste indépendante.

**Valeurs à renseigner lors du déploiement (pas de décision d'architecture supplémentaire) :**
- IDs réels de la guild, des canaux et des trois développeurs ; logins GitHub correspondants.
- Liste des repositories suivis et installation/permissions de la GitHub App.
- DNS, routes HTTPS et jetons d'authentification des clients IA.
- Volume SQLite et emplacement des sauvegardes.
- Canal d'activité, dépôt/branche des fiches, horaire, fuseau, modèle Ollama et limites d'entrée/sortie du rapport IA.

Toute extension fonctionnelle au-delà de ce périmètre fait l'objet d'une décision explicite.

## 16. Documentation technique officielle de référence

- [Interactions Discord](https://docs.discord.com/developers/platform/interactions) et [Gateway Discord](https://docs.discord.com/developers/events/gateway)
- [Serenity](https://docs.rs/serenity/) et [Poise](https://docs.rs/poise/)
- [Tokio](https://docs.rs/tokio/), [Axum](https://docs.rs/axum/) et [SQLx](https://docs.rs/sqlx/)
- [Événements webhook GitHub](https://docs.github.com/en/webhooks/webhook-events-and-payloads) et [validation des signatures](https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries)
- [Jobs GitHub Actions](https://docs.github.com/en/rest/actions/workflow-jobs) et [runners auto-hébergés](https://docs.github.com/en/rest/actions/self-hosted-runners)

---

**Principe directeur :** ce bot doit faciliter le développement de Rustkins par une petite équipe ; il ne doit jamais devenir une seconde plateforme CI/CD, un moteur d'IA généraliste ni une dépendance du produit Rustkins. Son unique génération IA reste le rapport d'activité local, borné et désactivable décrit dans ce document.
