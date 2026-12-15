# Réécriture de RustkinsDiscordBot en Rust

Plan de travail du 15 décembre 2026 · [Référence .NET après la PR #27](https://github.com/Rustkins-Project/RustkinsDiscordBot/tree/fd27369299dc10834a7f47fe7180f7c61982842f) · [Registre des 144 tests](04-registre-tests-rust.md)

> Ce plan est conservé comme document de conception initial. L’[architecture du code Rust](02-architecture.md), le [registre vérifié](04-registre-tests-rust.md) et le [rapport de recette](05-recette-rust.md) décrivent la livraison et les contrôles restant avant un déploiement.

## Décision proposée

Conserver le dépôt et son historique. Développer sur `rewrite/rust`, avec une PR en brouillon vers `main` et des commits relisibles par lot. Garder la version C# exécutable pendant la comparaison. Retirer .NET dans un dernier commit distinct une fois la parité démontrée.

**Premier résultat utilisable** à la fin de P04 — un développeur pose une question depuis le client actuel, l’équipe la traite dans un forum Discord, puis le client récupère la réponse exacte après redémarrage du bot. Ce parcours vérifie tôt l’API privée, les identités, SQLite, la reprise, Discord et la commande contextuelle, sans dépendre de GitHub ni d’Ollama pour l’essai.

**Critère de fusion** — les fonctionnalités D0 à D5, la maintenance et les outils d’exploitation passent la recette. Chaque cas .NET a une preuve Rust ou un remplacement motivé. Les clients existants fonctionnent sans modification.

### Référence et limites

- Le contenu local vérifié correspond à l’arbre Git de [`fd27369`](https://github.com/Rustkins-Project/RustkinsDiscordBot/commit/fd27369299dc10834a7f47fe7180f7c61982842f). La suite Release a réussi le 15 décembre 2026, avec 82 cas unitaires et 62 d’intégration. Cela établit la référence .NET. Les essais distants restent à réaliser pour Rust.
- Sources à conserver — [cahier des charges](01-cahier-des-charges.md), [architecture livrée](02-architecture.md), [contrat client](03-rustkins-skills-client-integration.md), [README de référence](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/README.md), code et tests. Si une description diverge du comportement observé, ajouter un test de caractérisation et consigner explicitement tout changement de comportement.
- Aucune mise en production à reprendre. Le plan prévoit une **base SQLite Rust neuve** dans un volume de recette distinct. Les éventuels fichiers et volumes .NET restent intacts. Vérifier avant bascule si des questions locales ou des IDs conservés par Skills doivent survivre. Dans ce cas, ajouter un import testé avant de changer de bot. Une base vierge ne restaure aucune donnée historique.
- Le bot reste un outil interne. GitHub et RustkinsActivity sont lus uniquement. Aucun ajout de commandes de review ou de fusion, de collecte de logs CI, de surveillance système, d’intégration Azure, de serveur MCP, de génération IA sur les discussions ou de reprise automatique des sessions d’agents.

## Ordre de réalisation

Chaque lot comporte du code, ses tests, les changements de configuration et la documentation associés. La colonne « Cas » compte les scénarios .NET attribués une seule fois à leur lot principal. Les nouveaux tests de panne et de bout en bout viennent en complément.

| Lot | Dépend de | Résultat vérifiable | Cas |
|---|---|---|---:|
| [P00](#p00) | — | Version de référence et données de comparaison figées | — |
| [P01 · D0](#p01) | P00 | Binaire, configuration, identité, santé et CI Rust | 9 |
| [P02 · D0](#p02) | P01 | Migrations, reprise et administration des neuf files | 17 |
| [P03 · Discord](#p03) | P01 | Adapter les cinq forums et recevoir une interaction | 16 |
| [P04 · D2](#p04) | P02, P03 | Question et validation de bout en bout avec Skills | 20 |
| [P05 · GitHub](#p05) | P02 | Authentification App et ingestion des webhooks | 5 |
| [P06 · D1](#p06) | P03, P05 | Un post suivi par PR et rappels durables | 17 |
| [P07 · D3](#p07) | P03, P05 | Échecs et retours au vert sans doublon | 10 |
| [P08 · D4](#p08) | P03, P05 | Runners et jobs, une alerte par épisode | 15 |
| [P09 · D5](#p09) | P03, P05 | Point factuel quotidien, même sans modèle | 14 |
| [P10 · D5](#p10) | P09 | Rapport IA local par profil et reprise séparée | 13 |
| [P11 · Maintenance](#p11) | P04, P06 à P10 | Purge, audit, sauvegarde et restauration testée | 8 |
| [P12 · Livraison](#p12) | P01 à P11 | Recette comparative, Docker et retrait de .NET | — |

P02 et P03 peuvent avancer en parallèle. P05 peut démarrer pendant P04. Après le socle GitHub et Discord, P06 à P09 sont indépendants si les contrats de stockage sont fixés. Pour une seule personne, suivre l’ordre du tableau. Pour plusieurs contributeurs, réserver les numéros de migration SQL et intégrer les petites PR dans `rewrite/rust`. Une seule PR livre la réécriture sur `main`.

## Architecture cible

Un package Cargo privé, un binaire et une bibliothèque testable. Un seul processus héberge HTTP, la connexion Discord et les tâches périodiques. Une seule instance consomme les files SQLite. Ollama reste un service local indépendant.

| Zone | Choix proposés | Frontière |
|---|---|---|
| `main.rs`, `lib.rs`, `config/` | Tokio, clap, tracing, configuration typée | Assemblage, modes CLI, logs JSON, arrêt coordonné |
| `domain/`, `questions/`, `pull_requests/`, `ci/`, `monitoring/`, `activity/` | Types Rust, erreurs explicites avec thiserror | Décisions métier, transitions et formatage testables avec une horloge injectée |
| `http/` | Axum, Serde, utoipa, Scalar | Authentification, limites, routage, contrats JSON et documentation |
| `discord/` | [Serenity](https://docs.rs/serenity/latest/serenity/model/id/struct.ChannelId.html) et [Poise](https://docs.rs/poise/latest/poise/macros/attr.command.html) | REST et Gateway via Serenity, commande sur message via Poise |
| `github/`, `ollama/` | reqwest, serde_json, JWT et HMAC | Clients séparés, pagination, délais, erreurs, secrets propres à chaque fournisseur |
| `storage/`, `migrations/` | SQLite et [migrations SQLx](https://docs.rs/sqlx/latest/sqlx/macro.migrate.html) | Transactions, contraintes, index et requêtes de reprise |
| `jobs/` | Tokio, chrono et chrono-tz | Boucles annulables, temporisation, échéances UTC et jours civils |
| `tests/` | SQLite temporaire sur disque, serveurs HTTP simulés, faux Discord | Même scénario rejouable après fermeture et réouverture de la base |

Les cas d’usage reçoivent des interfaces limitées aux appels externes nécessaires. Aucun type Serenity, Axum ou SQLx dans les règles métier. Les états persistés ont des valeurs textuelles explicites. Conserver les identifiants Discord sans perte de précision, y compris au-delà des entiers signés de SQLite, par exemple en texte décimal. Les temps d’exécution sont des instants UTC en millisecondes, la date d’un bilan est une date locale.

## Travaux par lot

<a id="p00"></a>

### P00 — Figer le point de comparaison

1. Au début des travaux, synchroniser `main` et vérifier son dernier commit. En cas de changement depuis `fd27369`, compléter le registre avant de continuer. Poser le tag annoté `legacy-dotnet` sur la dernière version de référence, puis créer `rewrite/rust` depuis celle-ci.
2. Conserver les projets C# à leur emplacement jusqu’à P12. Cargo peut utiliser `src/lib.rs`, `src/main.rs` et des modules Rust à côté des sous-dossiers C#. Isoler les répertoires de compilation, les bases et les ports de test. Utiliser temporairement un Dockerfile Rust distinct.
3. Enregistrer des jeux de données fictifs dans `tests/fixtures/` pour les webhooks signés, réponses REST paginées, interactions Discord, fiches Markdown et réponses Ollama. Capturer sur la version C# les statuts HTTP, en-têtes utiles, JSON, textes, embeds, marqueurs et effets attendus. Ne conserver aucun secret réel.
4. Comparer les deux implémentations sur les mêmes entrées. Fixer heure et identités ou normaliser uniquement les valeurs variables, comme les IDs générés et `traceId`. Vérifier les correspondances entre IDs et conserver la casse, les types, les valeurs nulles et l’ordre des effets. Éviter de connecter les deux versions aux mêmes forums et webhooks.

**Sortie** — une personne partant du commit de référence peut reproduire les tests .NET, expliquer les différences prévues et rejouer les premières données de comparaison hors ligne. Pour relancer la référence après restauration des dépendances, utiliser `dotnet test RustkinsDiscordBot.slnx --no-restore --configuration Release --logger trx`.

<a id="p01"></a>

### P01 — Exécutable, configuration et santé

- Initialiser Cargo, version de Rust épinglée, `Cargo.lock` versionné et CI dès le premier commit. Choisir à ce stade des versions compatibles de Poise et Serenity et compiler une commande contextuelle minimale.
- Reprendre le [fichier d’environnement de référence](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/.env.example) et le [mapping Compose](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/compose.yaml). Tester la correspondance des clés, valeurs par défaut et surcharges indexées, y compris `Team__Users__*`, `InternalApi__Clients__*`, `GitHub__AllowedRepositories__*`, `Monitoring__Runners__*`, `Discord__EnableGateway` et `ConnectionStrings__BotDb`.
- Valider les trois paires Discord/GitHub uniques, avec logins insensibles à la casse, le serveur, les cinq forums, la GitHub App, les dépôts autorisés, les horaires, le fuseau, les limites et les durées. Jeton de service et au moins un jeton client distinct, uniques et de 32 caractères minimum. Un client doit correspondre à un membre pour être authentifié.
- Prévoir les modes indépendants `--migrate`, `--health-check`, `--provision-ollama-model` et le démarrage normal. Chaque commande technique ne charge que sa configuration nécessaire. Le contrôle conteneur appelle `http://127.0.0.1:8080/health/ready` avec quatre secondes de délai et retourne 0 ou 1.
- Démarrer Axum, gérer les signaux d’arrêt, arrêter les nouvelles acquisitions puis annuler proprement les tâches. Rendre OpenAPI sur `/openapi/v1.json` et Scalar avec agent désactivé accessibles uniquement en développement. Enregistrer des logs JSON sans corps privés, clés PEM ni jetons.

**Sortie** — tester une configuration valide et les refus, le démarrage sans Gateway et les sondes. P01 définit la sonde de stockage derrière une interface, P02 vérifie sa réponse avec le vrai schéma.

### Contrat HTTP à figer dès P01

| Route | Accès | Comportement observable |
|---|---|---|
| `GET /health/live` | Sonde locale | 200, `status: live`. Aucune dépendance externe |
| `GET /health/ready` | Sonde locale | 200, `status: ready` si SQLite est accessible et à jour, sinon 503 |
| `GET /internal/status` | Service | 200, `status: available`, `teamMembersConfigured` et `queues` |
| `POST /internal/status/queues/{queue}/requeue` | Service | 200, `queue` et `requeued`. Nom inconnu → 404 `queue_not_found` |
| `POST /internal/questions` | Client IA | 202 après écriture durable, y compris pour un rejeu identique |
| `GET /internal/questions/{questionId}` | Client propriétaire | 200, question et éventuelle réponse. Absente ou autre propriétaire → 404 `question_not_found` |
| `POST /webhooks/github` | Signature GitHub | 202 enregistré, 200 doublon, 204 ignoré, 400 invalide, 401 signature refusée, 413 trop volumineux |

Sur les routes privées, comparer les empreintes des jetons en temps constant. Jeton absent ou invalide → 401 `unauthenticated` avec `WWW-Authenticate: Bearer`. Mauvais type de jeton → 403 `forbidden`. Tester les erreurs Problem Details avec `type`, `title`, `status`, `errorCode`, `traceId` et `errors` si présent. Conserver les chemins des champs imbriqués. Une erreur interne produit un 500 `unexpected_error` sans détail sensible. Tester explicitement les rejets des extracteurs Axum pour éviter de modifier les réponses publiques.

<a id="p02"></a>

### P02 — SQLite, reprise et exploitation

1. Créer les migrations SQL versionnées, les contraintes d’unicité et les index nécessaires aux neuf files. Tables proposées par domaine — PR, livraisons et rappels, questions et réponses, exécutions CI et notifications, runners et jobs, bilans et synthèses, audit et dernier succès par file. Vérifier les clés étrangères à chaque connexion.
2. Appliquer le schéma par `--migrate` uniquement. Détecter un fichier .NET existant avant toute écriture. Tester le second passage sans changement et la sonde sur une base vide, inaccessible, partiellement migrée et prête.
3. Enregistrer dans la même transaction l’état métier et l’opération à publier. Après validation de la transaction, effectuer l’appel externe, puis enregistrer son résultat. Ne jamais garder une transaction SQLite ouverte pendant un appel réseau. Au redémarrage, rechercher l’effet Discord déjà visible avant une nouvelle publication.
4. Au démarrage puis à chaque échéance, sélectionner en SQL les opérations dues, ordonnées et indexées par état et date. Lots de 20 pour les files PR, questions, CI et infrastructure. Empêcher les cycles concurrents d’une même file. Traiter les erreurs par opération et préserver le travail interrompu.
5. Pour les sept files hors activité, reprendre la temporisation `min(2^tentatives, 30) minutes × facteur de 0,8 à 1,2`, sans devancer le délai du fournisseur. Réessayer réseau, stockage, délais, limites, HTTP 408, 425, 429 et 5xx. Passer en échec au cinquième échec temporaire ou immédiatement pour une erreur définitive. Les deux files d’activité suivent P09 et P10.
6. Rendre le diagnostic et le rejeu administratifs opérationnels dès le socle. Conserver `name`, `pending`, `failed`, `oldestPendingAt`, `lastSucceededAt`, `lastAttemptedAt` et `lastError` avec leur nullabilité. Les deux derniers champs détaillent les tentatives des files d’activité. Journaliser les échecs définitifs et le nombre d’opérations relancées. Un rejeu cible uniquement les échecs de la file demandée.

| Noms publics des files | Cycle | Unicité ou reprise |
|---|---|---|
| `pull-request-deliveries`, `pull-request-reminders` | 30 s | Livraison et PR, puis PR et numéro du rappel |
| `question-publications`, `question-answer-notices` | 10 s | Question, index de partie, accusé de validation |
| `workflow-deliveries`, `workflow-notifications` | 10 s | Livraison puis transition CI identifiée |
| `infrastructure-notifications` | 5 min par défaut | Ressource, épisode et transition |
| `activity-digest-publications`, `activity-summary-publications` | 1 min | Date locale, étape et page Discord |

**Sortie** — injecter des lignes de test dans les neuf files. Vérifier le tri, la limite, le plan de requête, la persistance du dernier succès, la reprise après redémarrage et deux rejeux successifs dont le second retourne zéro. Refaire le test avec les producteurs réels à P12.

<a id="p03"></a>

### P03 — Forums Discord et commande sur message

- Configurer la Gateway avec le seul intent `Guilds`. Enregistrer « Valider comme réponse » dans le serveur configuré, avec nouvelle tentative après deux minutes en cas d’échec. En mode Gateway désactivé, aucune inscription. Vérifier les droits de lecture de l’historique, de création de posts et d’envoi dans les fils. Vérifier tôt sur un serveur d’essai que le message ciblé est disponible et que le report puis la réponse sont éphémères.
- Utiliser cinq forums créés manuellement, sans tag obligatoire — PR, questions, CI, infrastructure, activités. Porter la création d’un post avec son message initial, les réponses dans le fil, les embeds, la recherche de son parent, la modification et la réouverture avant édition si le fil est archivé. Distinguer les IDs du forum, du fil et du message.
- Reproduire les marqueurs exacts des cinq familles à partir des données de référence. Garder le suffixe dans le titre de 100 caractères maximum et dans le message initial. Échapper les entrées non fiables et tronquer sans casser les graphèmes. Désactiver les mentions par défaut. Seuls les IDs explicitement ciblés pour une PR ou son rappel peuvent être notifiés.
- Si les IDs sont connus, modifier directement. Si une confirmation a été perdue, rechercher le suffixe dans les fils actifs du bon forum et les archives publiques jusqu’à une heure avant la création de l’opération. Confirmer le marqueur du premier message et l’identité du bot, mise en cache. Pour les messages d’un fil, limiter la recherche à cinq pages de 100 et à la même fenêtre. Rendre les lectures annulables.
- Si le forum a changé ou si Discord confirme une disparition par 404 et code `10003` ou `10008`, rechercher puis recréer si nécessaire et mettre à jour les références. Un 403, un 429 ou une lecture interrompue ne justifie jamais de recréer le post.

**Sortie** — simuler une réponse Discord perdue et un faux marqueur d’un autre auteur. Retrouver le bon post, le désarchiver si nécessaire, le modifier une seule fois et vérifier les mentions réellement autorisées. Documenter la limite de déduplication lorsque le marqueur sort de la fenêtre de recherche.

<a id="p04"></a>

### P04 — Questions des agents et validation humaine

1. Reproduire le [contrat JSON de Skills](03-rustkins-skills-client-integration.md). Accepter `idempotency_key` UUID non nul, `title`, `question`, `context` non blancs et `references` obligatoire, éventuellement vide. Limites de 150, 4 000 et 2 000 unités UTF-16 pour les trois textes, dix références, libellé de 100 et URL HTTPS absolue de 500 maximum. Corps entier limité à 16 384 octets. Distinguer octets, unités UTF-16 de C# et graphèmes affichés.
2. Conserver la fenêtre fixe d’une heure par identité, 20 POST par défaut, rejoués compris. Répondre 429 `rate_limited` et `Retry-After` en secondes, 422 `invalid_question` pour une entrée invalide, 413 en dépassement de taille. Tester accents, guillemets, retours ligne, emoji et références nulles.
3. Déduire l’auteur du jeton. Assurer l’unicité en base de la paire propriétaire et clé. Comparer les valeurs de la demande avant rognage, indépendamment de l’ordre des propriétés JSON. Deux POST identiques, même concurrents, rendent le même `question_id`, généré séparément de la clé. Un contenu différent avec la même clé renvoie 409 `idempotency_conflict`.
4. Publier un post dans le forum des questions. Son fil porte la discussion. Aperçu de 1 900 unités maximum avec marqueur. Si nécessaire, publier la question entière en parties de 1 800 unités hors en-têtes et marqueurs indexés, en reprenant à la première partie manquante.
5. Pour la commande, vérifier serveur, fil ciblé, membre validateur autorisé, question ouverte, IDs valides et message non vide. Ignorer les commandes étrangères et les échanges ordinaires. Une transaction conditionnelle enregistre une seule réponse gagnante, son texte exact, le message, son auteur, le validateur, l’instant, l’audit et l’avis à envoyer. Auditer aussi les refus métier sans copier le texte. Modifier le post et accuser réception dans le fil, avec reprise indépendante de la validation.
6. Conserver les champs `question_id`, `status` (`pending` ou `answered`), `publication_status` (`pending`, `published`, `failed`), `discord_thread_url` et `answer`. Les deux derniers peuvent être nuls. Une réponse contient `content`, `discord_message_url`, `answered_by_discord_id`, `validated_by_discord_id` et `validated_at`. Rendre les IDs Discord en chaînes et l’horodatage avec décalage explicite.

**Sortie** — utiliser [le client existant](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/skills/rustkins-ask-team/scripts/questions.py) sans le modifier. Enchaîner `prepare`, `submit`, perte de réponse HTTP, nouvel envoi identique, `list`, `get`, validation dans Discord, redémarrage puis `get` depuis une nouvelle session. Vérifier le refus d’un autre propriétaire, deux validations simultanées, un auteur différent du validateur et la conservation du texte si le message est ensuite édité.

**Point à vérifier en recette** — lors d’une recréation dans un autre forum, le [contrôleur C#](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/src/RustkinsDiscordBot.Api/Questions/QuestionsController.cs) construit le lien de réponse avec le fil courant. Tester le lien après réparation. Si le message est resté dans le fil d’origine, documenter séparément la correction proposée pour conserver sa provenance.

<a id="p05"></a>

### P05 — GitHub App et webhooks

- Utiliser le PEM monté en lecture seule et la signature RS256 pour obtenir un jeton d’installation. Mutualiser le cache entre tous les clients, sérialiser le renouvellement deux minutes avant expiration et tester les appels simultanés. Reprendre les en-têtes GitHub, la pagination et les permissions minimales en lecture — métadonnées, PR, issues, checks, Actions et contenus du journal Activity. La permission d’organisation sur les runners auto-hébergés est nécessaire seulement pour les runners configurés.
- Distinguer le refus de permission d’un quota atteint, y compris sur 403. Tenir compte de `Retry-After`, `X-RateLimit-Remaining` et `X-RateLimit-Reset`. Pour une limitation avérée sans date, appliquer le délai de repli d’une minute.
- Limiter le webhook à 1 Mio, authentifier les octets bruts via `X-Hub-Signature-256` et HMAC-SHA256 avant désérialisation. Vérifier `X-GitHub-Delivery` UUID, `X-GitHub-Event`, le dépôt autorisé sans distinction de casse, la structure et les identifiants. Respecter les statuts du tableau HTTP.
- Accepter `pull_request`, `pull_request_review`, `pull_request_review_comment`, `issue_comment` lié à une PR, `check_run`, `check_suite` et `workflow_run` terminé. Un check peut concerner plusieurs PR. Dédupliquer chaque numéro et chaque livraison. Persister le nécessaire avant tout 202. Le traitement réseau métier est différé.

**Sortie** — rejouer une charge signée contenant deux PR dont une répétée, puis la rejouer après redémarrage. Deux opérations distinctes au total. Tester signature erronée, JSON invalide, dépôt exclu, événement inconnu, issue ordinaire, check sans PR et quota GitHub.

<a id="p06"></a>

### P06 — Suivi des PR et rappels

- Relire GitHub pour chaque événement et confirmer l’identité du dépôt. Conserver un post par dépôt et numéro. Couvrir création, édition, push, brouillon, prêt pour revue, changements de reviewers, commentaires, reviews, checks, fermeture, fusion et réouverture.
- Afficher en français titre, lien, auteur, description tronquée, branches, état, utilisateurs et équipes demandés. Additionner les commentaires généraux et de review. Compter les événements de review séparément du dernier avis décisif de chaque personne. `DISMISSED` annule un avis. Paginer les reviews et refuser explicitement un historique supérieur à 2 000 événements.
- Agréger les checks paginés du SHA de tête. Aucun check → « aucun ». Une conclusion `failure`, `timed_out`, `cancelled` ou `action_required` donne `failed`. À défaut, un check incomplet donne `pending`, sinon `success`.
- Premier rappel 48 h après création par défaut, suivants 48 h après la dernière réservation, plafond de deux, zéro les désactive. Réserver atomiquement l’ordinal et le compteur. Une demande à une équipe seule suffit. Revérifier l’état ouvert hors brouillon et les demandes de revue à la réservation puis à l’envoi. Chaque rappel a son propre post et son marqueur. Mentionner uniquement les reviewers demandés et connus. Conserver les compteurs lors des mises à jour.

**Sortie** — horloge simulée juste avant et à chaque seuil. Enchaîner brouillon, demande d’équipe, rappel, push, archivage, synchronisation et fusion. Aucun rappel après retrait des demandes ou fermeture, aucun doublon après reprise, une seule fiche suivie par PR.

<a id="p07"></a>

### P07 — Alertes GitHub Actions

- Pour `workflow_run.completed`, grouper par dépôt, workflow et première PR associée, sinon branche. Comparer `(run_number, run_attempt)`. Écarter les anciennes tentatives et doublons avant de demander les jobs. `cancelled` avance le curseur sans modifier l’état de panne. Seules `failure` et `success` changent cet état. Les autres conclusions sont ignorées pour D3.
- Lire les noms des jobs en échec de la tentative exacte, dans la limite de 20 pages de 100. Si la limite est dépassée ou la collecte échoue, publier sans les noms. Inclure dépôt, workflow, branche ou PR, SHA court, tentative, état et lien, sans demander les logs.
- Enregistrer changement et notification ensemble. Retenir une notification si une livraison plus récente est déjà en attente. Avant d’annuler une notification opposée non confirmée, chercher son marqueur sur Discord. Une alerte déjà visible compte comme envoyée. Tester la troncature de la liste de jobs tout en conservant le lien et le marqueur dans la limite de 2 000 unités Discord.

**Sortie** — succès ordinaire silencieux. Échecs successifs puis succès donnent une alerte et un rétablissement. Si le succès précède l’envoi de l’alerte, les deux restent silencieux. Refaire le scénario avec accusé perdu, rerun, annulation et ordre de livraison inversé.

<a id="p08"></a>

### P08 — Monitoring des runners et jobs

- Interroger immédiatement puis toutes les cinq minutes les runners d’organisation configurés par organisation et ID. La liste peut être vide. Après deux observations `offline` consécutives, alerter une fois. Annoncer le retour `online` uniquement si la panne a été annoncée.
- Pour chaque dépôt autorisé, paginer et dédupliquer les runs `queued` et `in_progress`, puis lire les jobs de la dernière tentative. Vérifier les plafonds de 10 pages de 100 runs par statut et de 20 pages de 100 jobs par run. Persister le début de l’attente à la première observation `queued`. Après 20 minutes par défaut, une alerte avec nom et lien par épisode. Résolution configurable, désactivée par défaut.
- Isoler les erreurs par source. Une pagination incomplète ou une panne GitHub ne clôture aucun épisode. Réconcilier les marqueurs avant changement de sens et annuler les notifications devenues obsolètes. Publier dans le forum infrastructure, sans mention.

**Sortie** — vérifier panne courte, panne confirmée, retour avant et après publication, rechute et réponse GitHub partielle. Pour un job, redémarrer à 19 minutes puis avancer à 20, résoudre puis remettre en attente. Tester les deux valeurs de l’option de résolution.

<a id="p09"></a>

### P09 — Point d’activité quotidien

1. Lire avec la GitHub App l’arbre récursif de `Rustkins-Project/RustkinsActivity` sur `main` par défaut, puis les blobs Markdown encodés en base64. Refuser un arbre tronqué, un encodage invalide ou un profil et un ID incompatibles avec `activities/YYYY/MM/<profil>/<id>.md`.
2. Reprendre le sous-ensemble de métadonnées lu par le bot — `id`, `profile`, `title`, `type`, `status`, `updated_at`. Tester les sept types, les cinq états, l’UTF-8, les valeurs citées et les sections « Résumé », « Journal », « Blocages et dépendances », « Résultat et vérifications » avec des exemples anonymisés du [format producteur](https://github.com/Rustkins-Project/RustkinsActivity/blob/main/templates/activity.md). Aucune dépendance aux brouillons ou à la CLI locale.
3. Vérifier les échéances au démarrage puis toutes les minutes. À 9 h, heure de Paris par défaut, traiter la période allant **de la veille à 9 h incluse au jour courant à 9 h exclue**. Pour le réglage de 24 h, utiliser les deux dates civiles locales, même sur une journée de 23 ou 25 h. Pour une autre durée, soustraire la durée réelle. Tester un horaire inexistant ou ambigu et les deux bornes exactes.
4. Traiter les dates antérieures déjà enregistrées et dues, même avant l’heure du jour. Ne créer que le bilan courant lorsqu’il est dû. Enregistrer la tentative avant la lecture, puis figer la période, les profils connus et les fiches avant publication. Inclure les activités `in_progress`, `blocked`, `paused` même anciennes, ainsi que toute fiche actualisée dans la fenêtre. Trier par profil puis titre.
5. Afficher date, profil, titre, type et statut en français, y compris le cas vide. Pages de 1 950 unités maximum avant marqueur, une publication de forum par page, intitulés de suite et profil répété. Réutiliser le marqueur de date et de page pour modifier les posts existants. Nouvelle tentative après 15 minutes configurables ou à l’échéance ultérieure du fournisseur. Arrêt après cinq échecs temporaires ou dès un échec définitif.

**Sortie** — couper l’envoi après une page, modifier les fiches sources puis redémarrer. Les pages proviennent toutes de l’instantané initial, sans doublon. Le résultat est identique avec Ollama arrêté et avec la synthèse désactivée.

<a id="p10"></a>

### P10 — Synthèse Ollama

- Conserver le modèle configurable `qwen3:4b`, l’image et le modèle verrouillés séparément par empreinte. `--provision-ollama-model` valide la configuration, appelle `/api/pull` puis vérifie `/api/tags`. Le bot revérifie l’empreinte avant de générer un rapport avec données. Une incohérence interdit l’appel à `/api/chat`.
- Démarrer chaque synthèse après publication factuelle réussie. Partir de la même période et retenir uniquement les fiches actualisées dans cette fenêtre. Garder les profils connus sans mise à jour et éviter un appel au modèle pour eux. Si la liste des profils est vide, conserver la page récapitulative.
- Générer par profil. Outre le profil et la période, n’envoyer que titre, statut, objectif, vérification envisagée, blocages et résultat déclaré. Exclure code, messages Discord, questions, conversations d’agents et logs GitHub. Traiter les fiches comme des données non fiables. Répartir les 16 000 caractères par défaut entre les fiches du profil. Si même la représentation minimale dépasse le budget, signaler un échec explicite. Limites initiales de 1 200 jetons et 360 secondes.
- Porter les consignes françaises et le schéma structuré `completed`, `in_progress`, `blockers`, `attention`. Contrôler chaque rubrique à partir des fiches de son statut. Reprendre les règles de longueur, de présence de termes sources (trois mots distincts d’au moins cinq caractères), d’exclusion des liens et de repli thématique du [générateur C#](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/src/RustkinsDiscordBot.Infrastructure/Activities/OllamaActivityDigestSummarizer.cs). Une rubrique inutilisable déclenche le repli local. Une réponse entièrement vide ou illisible est une erreur définitive rejouable.
- Figer la synthèse avant le premier envoi. Publier un encart par personne avec travaux terminés, travaux en cours, blocages et points de vigilance, textes par défaut et signalement des données fictives `[TEST]`. Préserver l’ordre, la période, les marqueurs distincts et les limites Discord.
- En cas d’indisponibilité temporaire, réessayer la synthèse seule à l’intervalle de D5, sans plafond de tentatives. Une erreur définitive reste rejouable manuellement. `ACTIVITY_SUMMARY_ENABLED=false` désactive les appels de synthèse du bot. Tester la réactivation avec des bilans déjà publiés sans rapport.

**Sortie** — simuler sept pannes locales puis un succès, et une panne Discord après génération. Aucun second point factuel, aucun nouvel appel au modèle pour une synthèse déjà enregistrée. Comparer les requêtes sortantes et les règles de validation avec un modèle simulé. Pour l’essai réel, évaluer la fidélité aux fiches et les rubriques, sans exiger deux textes générés identiques.

<a id="p11"></a>

### P11 — Rétention, audit et restauration

Lancer le nettoyage au démarrage puis toutes les 24 h, avec seuils UTC stricts et durées configurables. Utiliser des requêtes indexées et des lots SQL atomiques de 500, sans charger les historiques en mémoire.

| Données | Durée par défaut | Règle à vérifier |
|---|---:|---|
| PR fermées ou fusionnées | 90 jours | Première fermeture observée, remise à zéro à la réouverture. Préserver les PR avec livraison en attente. Supprimer PR et rappels ensemble |
| Livraisons GitHub et CI | 7 jours | Conserver les livraisons en attente |
| Notifications CI et infrastructure | 30 jours | Seulement terminées ou annulées, préserver les épisodes actifs |
| Audit des validations | 90 jours | Validateur, issue de la décision, référence et horodatage, sans texte privé |
| Questions et réponses | 0, illimité | Si durée positive, protéger publications ou avis en attente et réponses récentes |
| Bilans d’activité | Sans purge actuelle | Aucune expiration implicite ajoutée |

**Sortie** — tester un historique de plusieurs lots, une date exactement au seuil, une interruption entre lots et une erreur entre suppression des rappels et de la PR. Vérifier l’annulation de la transaction et les index avec `EXPLAIN QUERY PLAN`. Restaurer une sauvegarde cohérente dans un volume isolé puis contrôler intégrité SQLite, migrations, état des files et lecture d’une réponse.

La sauvegarde automatique est une amélioration identifiée dans [l’audit .NET](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/RAPPORT_AUDIT_TECHNIQUE.md). Conserver la procédure manuelle et tester la restauration pendant le portage. Traiter l’automatisation dans un chantier séparé.

<a id="p12"></a>

### P12 — Livraison, CI et retrait de .NET

**Automatisation à activer progressivement dès P01**

- Sur chaque PR, exécuter `cargo fmt --all -- --check`, `cargo clippy --locked --all-targets -- -D warnings`, `cargo test --locked` et `cargo build --release --locked`. Tester avec un fichier SQLite temporaire, les migrations sur base vide puis existante, les clients simulés et les données de référence. Aucun secret Discord, GitHub App ou Ollama requis en CI.
- Reprendre les [seuils de couverture](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/scripts/verify-coverage.ps1) comme objectifs — lignes et branches globales 80 % et 65 %, périmètre de l’ancienne API 65 % et 55 %. Inclure HTTP, hôte, Discord et tâches dans ce périmètre. Mesurer les lignes sur la chaîne stable. Le [mode branches de cargo-llvm-cov](https://github.com/taiki-e/cargo-llvm-cov) est expérimental. Le vérifier sur une chaîne dédiée épinglée et documenter les écarts de mesure. Ne déclarer aucun seuil atteint sans rapport.
- Publier synthèse et artefacts de tests et couverture, conserver la durée actuelle de sept jours, les droits de lecture minimaux et les actions épinglées. Construire l’image Docker en CI et tester le chemin de démarrage réel.
- Produire une image multiétape non-root, avec certificats, gestion des fuseaux, accès en écriture à `/data`, PEM monté en lecture seule et contrôle `--health-check`. Préserver les services `migrate`, `bot`, `ollama`, `ollama-model`, les volumes séparés et l’écoute hôte sur `127.0.0.1:8080` et `127.0.0.1:11434`. Seule la migration conditionne le démarrage du bot. Seul le webhook doit être relayé publiquement en HTTPS.
- Documenter installation, paramètres, rotation des secrets, permissions GitHub et Discord, mise à jour des empreintes, pannes, statut, rejeu, rétention et restauration. Mettre à jour README et architecture, conserver les exigences fonctionnelles et le guide Skills.

## Recette de fusion

Réaliser les essais automatisés avec horloge contrôlée et pannes injectées. Compléter par un serveur Discord d’essai, une GitHub App de test, des dépôts de test et un modèle local. Pour chaque ligne, joindre à la PR le nom du test ou le compte rendu expurgé, la version essayée, le résultat et les écarts.

| Vérification | Preuve attendue |
|---|---|
| Registre | 144 cas traités et justifiés, CI Rust verte sur une installation propre |
| HTTP | Les sept routes ont les mêmes statuts, en-têtes utiles et structures JSON. Les jetons service et client ne sont pas interchangeables |
| Discord | Les cinq forums fonctionnent, y compris après archivage, suppression, changement de forum et perte de confirmation. Aucun ping inattendu |
| Questions | Le vrai client Skills peut soumettre, reprendre puis relire le texte validé. Une discussion seule ne clôture rien |
| PR et CI | Une PR évolue sur le même post. Les rappels ciblent les bons comptes. Un échec suivi d’un succès donne exactement les deux messages attendus |
| Infrastructure | Un épisode produit une seule alerte. Une erreur de collecte ne provoque aucune résolution |
| Activité | Vérifier les deux changements d’heure, la pagination et le démarrage sans Ollama. Aucune donnée hors période envoyée au modèle |
| Durabilité | Tuer le processus après écriture avant 202, après envoi avant confirmation et après validation avant notification. Relancer sur le même fichier et comparer effets et états |
| Exploitation | Vérifier les neuf files, le rejeu, les trois modes CLI, l’arrêt propre et la restauration dans un volume isolé |
| Confidentialité | Des valeurs témoins placées dans les entrées privées sont absentes des journaux, erreurs, notifications non concernées et requêtes Ollama |

**Bascule proposée**

1. Conserver un rapport de comparaison avant retrait du C#. Chaque divergence encore ouverte doit avoir une décision explicite. La PR reste en brouillon tant qu’un parcours fonctionnel manque.
2. Supprimer les projets, tests, outils et workflows propres à .NET dans un commit dédié. Conserver les données de test neutres, les documents et les liens vers la référence. Relancer toute la CI et la recette de démarrage sur le dépôt final.
3. Fusionner la PR après revue. Pour les essais, arrêter l’ancienne instance avant de donner à Rust la même identité Discord ou le même flux de webhooks. Garder les volumes isolés.
4. En cas de retour arrière, arrêter Rust, archiver sa base et relancer le tag .NET avec sa propre configuration et son volume initial. Les nouvelles écritures Rust restent dans la base Rust. Avant toute remise en service sur des données utiles, réconcilier les opérations en attente et les publications déjà visibles.
