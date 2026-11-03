# Audit technique de RustkinsDiscordBot

**Date de l'audit :** 3 novembre 2026  
**Révision auditée :** `8f7706e3447f9c6795fdc53b6fc3092b5c25cf54` (`main`)  
**Grille de référence :** dépôt privé [`T-Rogier/development-agent-skills`](https://github.com/T-Rogier/development-agent-skills), révision `bb45fbcc48685f036afb8c810b59c2f0c23d66cb`, complétée par une revue indépendante du code et du cahier des charges.

## 1. Résumé exécutif

Le projet possède un socle globalement sérieux : séparation Domain/Application/Infrastructure/API lisible, configuration fortement typée, migrations versionnées, démarrage normal sans migration implicite, conteneur non-root, validation HMAC du webhook en temps constant, packages verrouillés, traitements différés persistés et tests d'intégration sur le vrai fournisseur SQLite.

Je n'ai trouvé ni secret commité, ni vulnérabilité NuGet connue, ni défaut P0 imposant l'arrêt immédiat du déploiement. En revanche, cinq risques P1 peuvent dégrader fortement la fiabilité en production : les recherches de marqueurs parcourent potentiellement tout l'historique Discord sans annulation, les files SQLite sont interrogées de manière linéaire et non indexée, les travaux en échec définitif sont invisibles et non rejouables, les références Discord supprimées ne sont pas réparées, et la sauvegarde SQLite n'est qu'une procédure manuelle.

### Priorités

| Priorité | Signification | Nombre |
|---|---|---:|
| P0 | Critique : compromission ou perte de données imminente | 0 |
| P1 | Élevée : fiabilité, disponibilité ou récupération fortement affectée | 5 |
| P2 | Moyenne : sécurité en profondeur, contrat, testabilité ou robustesse | 7 |
| P3 | Faible : dette technique, maintenance et durcissement | 8 |

## 2. Vérifications exécutées

| Vérification | Résultat |
|---|---|
| `dotnet restore RustkinsDiscordBot.slnx --locked-mode` | Réussite |
| Build Release avec `--warnaserror` | Réussite, 0 avertissement |
| Tests xUnit | 37 réussis, 0 échec |
| `csharpier check .` | 143 fichiers conformes |
| `dotnet-ef migrations has-pending-model-changes` | Aucun changement de modèle en attente |
| Audit NuGet direct et transitif | Aucun package vulnérable signalé par NuGet le 3 novembre 2026 |
| Couverture Coverlet ponctuelle | 84,17 % lignes, 55,05 % branches ; API : 45,65 % lignes et 38,43 % branches |
| Construction Docker locale | Non exécutée : Docker n'est pas installé dans l'environnement d'audit ; la CI contient bien un `docker build` |

La couverture globale est embellie par les migrations EF générées. La faiblesse utile à retenir est la couverture de la couche API, où se trouvent les workers et adaptateurs Discord les plus exposés aux pannes.

## 3. Constats P1 — priorité élevée

### P1-01 — Les recherches de marqueurs parcourent l'historique Discord sans borne ni annulation

**Constat.** Les quatre adaptateurs Discord appellent `GetMessagesAsync` sans `PaginationProperties` bornées et énumèrent le résultat sans `WithCancellation(cancellationToken)` :

- [DiscordPullRequestMessages.cs](src/RustkinsDiscordBot.Api/PullRequests/DiscordPullRequestMessages.cs#L39) et [DiscordPullRequestMessages.cs](src/RustkinsDiscordBot.Api/PullRequests/DiscordPullRequestMessages.cs#L75) ;
- [DiscordQuestionMessages.cs](src/RustkinsDiscordBot.Api/Questions/DiscordQuestionMessages.cs#L25), [DiscordQuestionMessages.cs](src/RustkinsDiscordBot.Api/Questions/DiscordQuestionMessages.cs#L89) et [DiscordQuestionMessages.cs](src/RustkinsDiscordBot.Api/Questions/DiscordQuestionMessages.cs#L130) ;
- [DiscordWorkflowMessages.cs](src/RustkinsDiscordBot.Api/ContinuousIntegration/DiscordWorkflowMessages.cs#L39) ;
- [DiscordInfrastructureMessages.cs](src/RustkinsDiscordBot.Api/Monitoring/DiscordInfrastructureMessages.cs#L22).

NetCord expose ici un `IAsyncEnumerable` paginé sans paramètre d'annulation direct. L'API Discord renvoie au maximum 100 messages par requête, 50 par défaut. Une recherche ancienne implique donc une succession de requêtes réseau. Voir la documentation [NetCord `GetMessagesAsync`](https://netcord.dev/docs/NetCord.Rest.RestClient.html) et [Discord « Get Channel Messages »](https://docs.discord.com/developers/resources/message#get-channel-messages).

**Impact.** Le coût d'une notification augmente avec l'âge du canal. Une reprise après perte d'accusé local peut provoquer beaucoup d'appels, atteindre les limites Discord, bloquer un cycle de worker et retarder l'arrêt du processus. Les notifications CI et infrastructure effectuent cette recherche avant chaque envoi, pas uniquement dans un mode exceptionnel de réparation.

**Correction recommandée.** Introduire un composant de réconciliation borné : fenêtre temporelle et nombre maximal de pages explicites, `WithCancellation(cancellationToken)`, cache de l'identité du bot, et accès direct par `GetMessageAsync` dès qu'un ID est connu. Conserver le marqueur, mais ne scanner qu'une fenêtre compatible avec la date de création de l'opération durable. Ajouter des tests simulant plus de 100 messages, un marqueur ancien et une annulation.

### P1-02 — Les files persistées font des balayages linéaires et filtrent les échéances en mémoire

**Constat.** Les méthodes de lecture chargent toutes les lignes `pending`, puis appliquent `NextAttemptAt <= now`, le tri et `Take(20)` côté .NET :

- [SqlitePullRequestStore.cs](src/RustkinsDiscordBot.Infrastructure/PullRequests/SqlitePullRequestStore.cs#L47) et [SqlitePullRequestStore.cs](src/RustkinsDiscordBot.Infrastructure/PullRequests/SqlitePullRequestStore.cs#L178) ;
- [SqliteQuestionStore.cs](src/RustkinsDiscordBot.Infrastructure/Questions/SqliteQuestionStore.cs#L76) et [SqliteQuestionStore.cs](src/RustkinsDiscordBot.Infrastructure/Questions/SqliteQuestionStore.cs#L197) ;
- [SqliteWorkflowStore.cs](src/RustkinsDiscordBot.Infrastructure/ContinuousIntegration/SqliteWorkflowStore.cs#L76) et [SqliteWorkflowStore.cs](src/RustkinsDiscordBot.Infrastructure/ContinuousIntegration/SqliteWorkflowStore.cs#L170) ;
- [SqliteInfrastructureStore.cs](src/RustkinsDiscordBot.Infrastructure/Monitoring/SqliteInfrastructureStore.cs#L207).

Le modèle ne crée pas d'index composite sur `(State, NextAttemptAt)` ou les champs équivalents dans [BotDbContext.cs](src/RustkinsDiscordBot.Infrastructure/BotDbContext.cs#L22). La rétention par défaut des questions est illimitée, et plusieurs nettoyages chargent aussi des tables entières dans [SqliteRetentionStore.cs](src/RustkinsDiscordBot.Infrastructure/Retention/SqliteRetentionStore.cs#L15).

**Impact.** Chaque cycle de 10 ou 30 secondes peut scanner une part croissante de la base. Un backlog important ou une longue conservation peut ralentir toutes les fonctions du bot, augmenter la contention SQLite et transformer une panne Discord/GitHub en panne générale du service.

**Correction recommandée.** Stocker les échéances sous une forme SQLite naturellement ordonnable (par exemple epoch UTC entier), créer des index composites par état et échéance, puis exécuter `Where` + `OrderBy` + `Take` en SQL. Faire de même pour les purges avec des suppressions ensemblistes et bornées. Vérifier les plans de requête et ajouter un test de volume représentatif.

### P1-03 — Les échecs définitifs sont invisibles et non rejouables

**Constat.** Après cinq erreurs, les stores basculent l'opération en `failed`, tandis que les workers ne relisent que `pending`. Exemples : [SqliteQuestionStore.cs](src/RustkinsDiscordBot.Infrastructure/Questions/SqliteQuestionStore.cs#L113), [SqlitePullRequestStore.cs](src/RustkinsDiscordBot.Infrastructure/PullRequests/SqlitePullRequestStore.cs#L118), [SqliteWorkflowStore.cs](src/RustkinsDiscordBot.Infrastructure/ContinuousIntegration/SqliteWorkflowStore.cs#L153) et [SqliteInfrastructureStore.cs](src/RustkinsDiscordBot.Infrastructure/Monitoring/SqliteInfrastructureStore.cs#L233).

`/internal/status` ne publie que le nombre de membres configurés dans [InternalStatusController.cs](src/RustkinsDiscordBot.Api/Http/InternalStatusController.cs#L12). Il n'existe ni compteur de backlog/dead-letter, ni route de réexécution, ni alerte dédiée. La documentation demande simplement de consulter les logs après cinq tentatives dans [README.md](README.md#L31).

**Impact.** Une indisponibilité Discord d'environ une demi-heure suffit à perdre définitivement une question ou une notification sans signal visible pour le client. Une question reste `pending` côté API alors que sa publication est `failed`, donc l'appelant ne peut pas distinguer « en cours » de « abandonnée ».

**Correction recommandée.** Ajouter un état opérationnel exposé de façon protégée : nombres `pending/failed`, plus ancienne échéance, dernier succès par flux. Prévoir une commande/route d'administration idempotente de requeue, ou une politique de retry durable plus longue avec dead-letter explicite. Alerter sur le passage en `failed` et documenter la procédure de réparation sans modification SQL manuelle.

### P1-04 — Une référence Discord supprimée rend le suivi irrécupérable

**Constat.** Lorsqu'une PR possède déjà `DiscordChannelId`/`DiscordMessageId`, l'adaptateur appelle directement `ModifyMessageAsync` et ne traite pas le cas « message/canal introuvable » : [DiscordPullRequestMessages.cs](src/RustkinsDiscordBot.Api/PullRequests/DiscordPullRequestMessages.cs#L24). Les cinq retries rejouent donc exactement le même ID invalide. La notification de réponse fait de même pour le message principal dans [DiscordQuestionMessages.cs](src/RustkinsDiscordBot.Api/Questions/DiscordQuestionMessages.cs#L119).

**Impact.** Une suppression manuelle, un déplacement de canal, une perte de permission ou une recréation de canal peut casser définitivement le suivi d'une PR ou l'accusé de réponse. Le mécanisme de marqueur n'est utilisé que lorsque l'ID local est absent, pas lorsqu'il est périmé.

**Correction recommandée.** Distinguer précisément les erreurs Discord : sur `404/Unknown Message/Unknown Channel`, invalider atomiquement la référence et recréer/réconcilier le message dans le canal configuré ; ne pas appliquer cette réparation aux erreurs transitoires. Tester la suppression du message, le changement de canal et la perte temporaire de permission.

### P1-05 — La sauvegarde de la base repose uniquement sur une action humaine

**Constat.** Le déploiement utilise un unique volume nommé `bot-data` dans [compose.yaml](compose.yaml#L1). Le cahier des charges demande de sauvegarder SQLite et de tester une restauration, mais le dépôt ne contient ni tâche planifiée, ni politique de rétention de sauvegarde, ni contrôle de fraîcheur. [README.md](README.md#L77) décrit seulement une procédure manuelle.

**Impact.** La perte du volume, une corruption ou une mauvaise opération supprime les questions, réponses validées, états de notification et audits. Les questions sont conservées indéfiniment par défaut, ce qui augmente la valeur et la taille du seul fichier à protéger.

**Correction recommandée.** Automatiser une sauvegarde SQLite cohérente (`sqlite3 .backup`, Litestream ou outil équivalent), vers un stockage distinct et chiffré, avec rétention, alerte de fraîcheur et restauration testée périodiquement. Définir RPO/RTO et inclure le test de restauration dans l'exploitation, pas seulement dans la documentation.

## 4. Constats P2 — priorité moyenne

### P2-02 — Le contrat d'erreur HTTP est incohérent

`QuestionsController` contient ses propres `try/catch` et renvoie un Problem Details générique sans erreurs par champ : [QuestionsController.cs](src/RustkinsDiscordBot.Api/Questions/QuestionsController.cs#L27). En parallèle, `[ApiController]` transforme automatiquement certaines erreurs de binding en `400`, alors que la validation métier retourne `422`. ASP.NET documente ce comportement automatique [ici](https://learn.microsoft.com/aspnet/core/web-api/?view=aspnetcore-10.0#automatic-http-400-responses).

Un même payload invalide peut donc produire 400 ou 422 avec des formes différentes, et le handler global [ApiExceptionHandler.cs](src/RustkinsDiscordBot.Api/Http/ApiExceptionHandler.cs#L11) ne connaît que le 500. Centraliser les exceptions typées `validation/conflict/not-found`, configurer `InvalidModelStateResponseFactory` pour le contrat choisi, fournir `errors` avec les noms JSON et tester chaque forme.

### P2-03 — La policy « InternalApi » autorise aussi les jetons IA

Le handler authentifie le jeton de service et les jetons IA sous le même schéma dans [ServiceTokenAuthenticationHandler.cs](src/RustkinsDiscordBot.Api/Security/ServiceTokenAuthenticationHandler.cs#L38). La policy `InternalApi` exige seulement un utilisateur authentifié dans [HostSecurityServiceCollectionExtensions.cs](src/RustkinsDiscordBot.Api/Extensions/HostSecurityServiceCollectionExtensions.cs#L37). Un jeton IA peut donc appeler `/internal/status`, alors que la documentation indique que ce point exige `InternalApi__ServiceToken` dans [README.md](README.md#L69).

L'information exposée est limitée, mais le principe de moindre privilège n'est pas respecté. Ajouter un claim stable du type `credential_kind=service|ai-client`, exiger `service` sur la policy `InternalApi`, et ajouter le test « AI client -> 403 sur status ».

### P2-04 — Le contenu externe peut imiter la mise en forme du bot et la troncature peut couper un caractère Unicode

Les titres, descriptions et noms venant de GitHub neutralisent `@` mais pas le Markdown Discord. Un contributeur peut injecter titres, liens, blocs de code ou citations donnant à un message du bot une apparence trompeuse. `AllowedMentions` empêche les pings réels, mais pas l'usurpation visuelle.

De plus, plusieurs troncatures utilisent `value[..maximum]` ou une coupe globale sans protéger les paires de substitution : [PullRequestCoordinator.cs](src/RustkinsDiscordBot.Application/PullRequests/PullRequestCoordinator.cs#L97), [DiscordWorkflowMessages.cs](src/RustkinsDiscordBot.Api/ContinuousIntegration/DiscordWorkflowMessages.cs#L88) et [DiscordInfrastructureMessages.cs](src/RustkinsDiscordBot.Api/Monitoring/DiscordInfrastructureMessages.cs#L62). Le formateur de questions traite déjà ce cas correctement.

Utiliser des embeds/champs structurés ou échapper le Markdown non fiable, puis factoriser une troncature basée sur `Rune`/graphemes. Ajouter des tests avec emojis, Markdown, backticks, spoilers et chaînes proches des limites Discord.

### P2-05 — La stratégie de retry traite toutes les exceptions comme transitoires et sans jitter

Les workers capturent presque toujours `Exception` puis rejouent, sans distinguer 401/403/404/422 des 429/5xx/timeouts. Les délais sont exponentiels mais sans jitter. Une mauvaise permission ou une configuration invalide consomme donc cinq tentatives inutiles ; une panne commune synchronise les retries des différents workers.

Classifier les erreurs par fournisseur, respecter `Retry-After`, appliquer un backoff borné avec jitter pour les erreurs transitoires, envoyer directement les erreurs déterministes vers une dead-letter diagnostiquable et conserver un code d'erreur stable plutôt que le seul nom de type d'exception.

### P2-06 — Les tests ne couvrent pas les adaptateurs et scénarios de panne les plus risqués

La suite couvre bien les transitions SQLite, l'idempotence et plusieurs reprises entre `DbContext`. En revanche, la couche API n'atteint que 45,65 % de lignes et 38,43 % de branches lors de la mesure ponctuelle. Les méthodes réelles de scan/envoi Discord, les boucles de workers, le handler d'interaction, le handler d'exception, la suppression d'un message et la concurrence multi-worker sont peu ou pas exercés.

Ajouter des tests d'adaptateur avec un serveur HTTP Discord contrôlé, des tests de cancellation/pagination, une matrice « effet externe réussi puis commit local échoué », deux scopes concurrents sur la vraie base, et les tests de contrat HTTP 400/401/403/409/422/429/500. Collecter la couverture en CI comme indicateur, sans en faire un objectif aveugle.

### P2-07 — Le temps système est accédé directement partout

`DateTimeOffset.UtcNow` est utilisé dans Application, Infrastructure et les workers, notamment [QuestionWorkflow.cs](src/RustkinsDiscordBot.Application/Questions/QuestionWorkflow.cs#L17), [SqlitePullRequestStore.cs](src/RustkinsDiscordBot.Infrastructure/PullRequests/SqlitePullRequestStore.cs#L11) et [WorkflowWorker.cs](src/RustkinsDiscordBot.Api/ContinuousIntegration/WorkflowWorker.cs#L33). Cela rend les tests de délais/retries dépendants de l'horloge réelle et peut produire plusieurs instants légèrement différents dans une même opération.

Injecter le `TimeProvider` .NET, capturer `now` une fois par cas d'usage/transaction et utiliser `PeriodicTimer(interval, timeProvider)` afin de tester les cycles sans attente réelle.

### P2-09 — Le cache du jeton GitHub App est lié à une instance transitoire

`GitHubApiClient` contient le jeton d'installation et son verrou de rafraîchissement dans l'instance [GitHubApiClient.cs](src/RustkinsDiscordBot.Infrastructure/GitHub/GitHubApiClient.cs#L9), mais il est enregistré comme typed client `HttpClient`, donc recréé au gré des scopes [InfrastructureGitHubServiceCollectionExtensions.cs](src/RustkinsDiscordBot.Infrastructure/Extensions/InfrastructureGitHubServiceCollectionExtensions.cs#L30). Chaque worker ouvre un nouveau scope à chaque cycle, ce qui réduit fortement l'utilité du cache et relit le PEM.

Extraire un `GitHubInstallationTokenProvider` singleton thread-safe, gardant uniquement le jeton court et son expiration, tandis que le `HttpClient` reste géré par la factory. Ajouter une stratégie réseau explicite et bornée pour 429/5xx/timeouts, avec respect des en-têtes GitHub.

## 5. Constats P3 — priorité faible

### P3-01 — Application dépend du shared framework ASP.NET Core

[RustkinsDiscordBot.Application.csproj](src/RustkinsDiscordBot.Application/RustkinsDiscordBot.Application.csproj#L1) référence `Microsoft.AspNetCore.App` alors que le code Application utilise surtout les abstractions `Microsoft.Extensions.*`. Cette référence élargit inutilement la frontière interne et contredit partiellement l'objectif d'indépendance au transport. Référencer uniquement les packages d'abstractions nécessaires, ou déplacer la composition DI vers l'API.

### P3-02 — Les états métier et techniques sont des chaînes magiques

`pending`, `answered`, `failure`, `recovery`, `runner-offline`, etc. sont répétés dans plusieurs couches. Une faute de frappe reste compilable et les transitions valides ne sont pas exprimées par le type. Introduire des enums ou value objects persistés avec conversion explicite, sans fabriquer un framework générique de workflow.

### P3-03 — La CI mérite un durcissement de disponibilité et de supply chain

[ci.yml](.github/workflows/ci.yml#L1) est lisible et applique les bonnes portes principales, mais il manque `timeout-minutes`, `concurrency` pour annuler les validations PR obsolètes, l'export TRX en cas d'échec et le pinning immuable des actions tierces. Ajouter ces éléments et conserver `permissions: contents: read`. Le pinning par SHA est préférable pour les actions sensibles ; les tags `@v4` sont mutables.

### P3-04 — L'image Docker n'est pas totalement reproductible ni minimale

[Dockerfile](Dockerfile#L1) utilise les tags flottants `sdk:10.0` et `aspnet:10.0`, puis installe `curl` uniquement pour le healthcheck. Épingler au minimum le patch/digest selon la politique de mise à jour, et évaluer un probe ne nécessitant pas un paquet additionnel. Ajouter en CI un démarrage/smoke test de l'image produite, pas seulement sa construction.

### P3-05 — La dépendance Discord est encore une bêta

Le runtime dépend de `NetCord.Hosting 1.0.0-beta.28` dans [Directory.Packages.props](Directory.Packages.props#L1). Au jour de l'audit, NuGet propose `beta.29`. Une bêta n'est pas nécessairement impropre, mais elle augmente le risque de rupture et exige des tests d'adaptateur solides. Examiner le changelog, mettre à jour prudemment et définir une politique explicite d'acceptation des préversions.

### P3-06 — Le contrat OpenAPI n'est ni versionné ni vérifié en CI

OpenAPI/Scalar n'est exposé qu'en développement, ce qui est raisonnable pour une API privée. Cependant, le package de versioning est seulement déclaré dans le catalogue central sans être utilisé, les routes restent `/internal/*`, et la CI ne génère pas le document. Le document d'architecture prévoit une version explicite lors d'une rupture : formaliser dès maintenant la règle, supprimer la version de package inutilisée si elle n'est pas encore nécessaire, et ajouter un test/snapshot de génération pour les routes clients IA.

### P3-07 — Le rate limiting n'aide pas le client à reprendre proprement

La réponse 429 est un Problem Details correct, mais [HostHttpServiceCollectionExtensions.cs](src/RustkinsDiscordBot.Api/Extensions/HostHttpServiceCollectionExtensions.cs#L35) ne renvoie pas `Retry-After`. Le compteur est en mémoire, donc réinitialisé au redémarrage et non partagé entre replicas. Ajouter `Retry-After` depuis les métadonnées du lease ; documenter le caractère mono-instance ou adopter un quota partagé si le déploiement évolue.

### P3-08 — Quelques limites fonctionnelles GitHub sont silencieuses

[GitHubPullRequestSource.cs](src/RustkinsDiscordBot.Infrastructure/PullRequests/GitHubPullRequestSource.cs#L102) arrête silencieusement la lecture des reviews après 20 pages, contrairement au lecteur de jobs qui lève une erreur d'incomplétude. Les `requested_teams` ne sont pas pris en compte, uniquement `requested_reviewers`. Ces cas sont rares pour une équipe de trois personnes, mais il vaut mieux détecter explicitement une réponse incomplète et décider/documenter le traitement des demandes de review par équipe.

## 6. Points positifs à conserver

- La migration est une étape séparée du démarrage normal ; le conteneur applicatif ne lance pas `Database.Migrate()` automatiquement.
- Le webhook vérifie la signature HMAC SHA-256 en temps constant, limite la taille du payload et utilise `X-GitHub-Delivery` pour l'idempotence. Les recommandations GitHub sur secret, HTTPS, délai de réponse et identifiant de livraison sont pertinentes pour le proxy de production : [bonnes pratiques webhook GitHub](https://docs.github.com/en/webhooks/using-webhooks/best-practices-for-using-webhooks).
- Les tokens internes ont une longueur minimale, ne sont pas journalisés et sont comparés sur leur hash en temps constant.
- Les opérations importantes sont persistées avant la réponse ou avant l'effet externe ; les marqueurs Discord traitent plusieurs fenêtres de crash réelles.
- Les packages sont centralisés et verrouillés ; le SDK, CSharpier et `dotnet-ef` sont épinglés.
- Le conteneur final utilise l'image runtime, tourne sous l'utilisateur `app`, conserve SQLite dans un volume et n'expose le port que sur loopback dans Compose.
- Les tests utilisent SQLite avec les migrations réelles et couvrent correctement les transitions CI, monitoring, rétention et idempotence.
- L'absence de MediatR n'est pas considérée comme un défaut : l'architecture existante possède déjà des coordinateurs explicites, et le dépôt documente une décision YAGNI cohérente.
- L'absence de Testcontainers n'est pas un défaut pour SQLite : les tests utilisent bien la famille de fournisseur réellement déployée.

## 7. Ordre de correction recommandé

1. **Rendre l'exploitation observable et récupérable** : dead-letter, compteurs, requeue, sauvegardes automatisées.
2. **Borner les I/O externes** : recherches Discord paginées/annulables, fallback sur références supprimées, classification des erreurs.
3. **Rendre les files efficaces** : timestamps requêtables, index et sélection SQL bornée.
4. **Stabiliser les contrats** : policy service/IA, erreurs 422 homogènes et `Retry-After`.
5. **Fermer les trous de test** : adaptateurs Discord réels simulés, crash windows, concurrence, Unicode/Markdown, couverture API en CI.
6. **Traiter la dette P3** : frontières de dépendances, types d'état, CI/Docker, NetCord et contrat OpenAPI.

## 8. Critères de sortie proposés

Le premier lot de remédiation peut être considéré comme terminé quand :

- aucune recherche Discord ne dépasse une borne documentée et toutes sont annulables ;
- une référence Discord supprimée converge automatiquement vers un nouvel état valide ;
- les requêtes de files sont exécutées en SQL avec index et lot borné ;
- tout passage en `failed` est visible, alerté et rejouable de façon idempotente ;
- une sauvegarde automatisée a été restaurée avec succès dans un volume isolé ;
- les contrats 401/403/409/422/429/500 sont testés et stables ;
- les tests d'adaptateur couvrent pagination, annulation, message supprimé et fenêtre « envoi réussi / commit local échoué ».
