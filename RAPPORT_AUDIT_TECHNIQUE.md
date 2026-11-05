# Audit technique de RustkinsDiscordBot — constats encore ouverts

**Date de la revue :** 5 novembre 2026
**Révision auditée :** `48f8ff537e06052dd27f0d40e7b5aaec88441a2c` (`fix/separate-service-ai-credentials`)
**Révision de l'audit précédent :** `8f7706e3447f9c6795fdc53b6fc3092b5c25cf54`

Ce document remplace l'état du 3 novembre 2026. Il ne conserve que les problèmes encore vérifiables dans le code actuel et les nouveaux écarts apparus depuis. Les anciens constats corrigés ont été retirés au lieu d'être conservés comme historique.

## 1. Résumé exécutif

La majorité des remédiations de l'audit précédent est effective : scans Discord bornés et annulables, références supprimées réparables, files SQLite indexées et interrogées en SQL, dead-letter visible et rejouable, erreurs HTTP homogènes, classification des pannes fournisseur, `TimeProvider`, cache GitHub App partagé, CI durcie et couverture désormais contrôlée.

Aucun P0 n'a été identifié. Le principal risque restant est toujours la perte du fichier SQLite : le dépôt documente une sauvegarde manuelle, mais ne l'automatise ni ne vérifie sa restauration. Quatre constats P2 subsistent autour des purges SQLite, des adaptateurs Discord, de l'exploitation du point d'activité et de la divergence du cahier des charges. La remédiation des chaînes magiques est incomplète et les nouvelles fonctions d'activité en ont réintroduit.

| Priorité | Signification | Nombre |
|---|---|---:|
| P0 | Critique : compromission ou perte de données imminente | 0 |
| P1 | Élevée : fiabilité, disponibilité ou récupération fortement affectée | 1 |
| P2 | Moyenne : sécurité en profondeur, exploitation, contrat ou robustesse | 4 |
| P3 | Faible : dette technique, maintenance et reproductibilité | 2 |

## 2. Vérifications exécutées

| Vérification | Résultat |
|---|---|
| `dotnet restore RustkinsDiscordBot.slnx --locked-mode` | Réussite |
| Build Release avec `--warnaserror` | Réussite, 0 avertissement |
| Tests unitaires | 48 réussis, 0 échec |
| Tests d'intégration | 54 réussis, 0 échec |
| `csharpier check .` | 230 fichiers conformes |
| `dotnet-ef migrations has-pending-model-changes` | Aucun changement de modèle en attente |
| Audit NuGet direct et transitif | Aucun package vulnérable signalé par NuGet le 5 novembre 2026 |
| Couverture fusionnée hors migrations générées | 82,2 % lignes, 67,1 % branches ; API : 67,6 % lignes et 56,3 % branches |
| Seuils de `scripts/verify-coverage.ps1` | Tous respectés |
| Construction Docker locale | Non exécutée : Docker n'est pas installé dans l'environnement de revue ; la CI construit l'image |

## 3. Constat P1 — priorité élevée

### P1-05 — La sauvegarde SQLite repose toujours sur une action humaine

**Constat.** Compose ne déclare qu'un volume persistant `bot-data` partagé par la migration et le bot ([compose.yaml](compose.yaml#L1)). La seule procédure se limite à « sauvegarder régulièrement » et à tester manuellement une restauration ([README.md](README.md#L105)). Il n'existe ni tâche de sauvegarde, ni stockage distinct, ni politique de rétention, ni contrôle de fraîcheur, ni test automatisé de restauration.

**Impact.** La perte ou la corruption du volume supprime les questions, réponses validées, états de notifications, synthèses d'activité et audits. `Retention__QuestionsDays=0` conserve en plus les questions sans limite par défaut, ce qui augmente la valeur du fichier unique.

**Correction recommandée.** Automatiser une sauvegarde cohérente (`sqlite3 .backup`, Litestream ou équivalent) vers un stockage distinct et chiffré. Définir RPO/RTO, rétention et alerte de fraîcheur, puis restaurer périodiquement une sauvegarde dans un volume isolé et vérifier migration, intégrité SQLite et `/health/ready`.

## 4. Constats P2 — priorité moyenne

### P2-06 — Les appels Discord réels restent la principale zone peu testée

**Constat.** La couverture globale et celle de l'API ont nettement progressé et sont maintenant contrôlées en CI. La mesure actuelle montre toutefois 6,9 % de lignes pour `DiscordPullRequestMessages`, 21 % pour `DiscordQuestionMessages`, 28,9 % pour `DiscordInfrastructureMessages` et 30,7 % pour `DiscordMessageReconciler`. Les tests couvrent surtout les formateurs, workers et helpers de réparation ; ils ne font pas traverser à la majorité des adaptateurs les réponses HTTP Discord, la pagination NetCord et les fenêtres « effet externe réussi, commit local échoué ».

**Impact.** Les scénarios les plus dépendants du comportement de NetCord et de Discord peuvent régresser malgré le seuil global : création/modification de message, thread, pagination, 404 précis, 403 temporaire, 429 et annulation.

**Correction recommandée.** Introduire une frontière REST Discord testable ou un serveur HTTP contrôlé compatible avec le client utilisé. Couvrir chaque adaptateur avec au moins les cas succès, annulation, pagination, référence absente, erreur déterministe et rate limit. Conserver les seuils globaux, mais ajouter un suivi ciblé des adaptateurs au lieu d'augmenter aveuglément le pourcentage général.

### P2-10 — Les purges chargent encore des historiques complets en mémoire

**Constat.** Les lectures fréquentes des files ont bien été corrigées, mais la purge quotidienne matérialise encore de larges ensembles avant de filtrer ou supprimer : toutes les livraisons terminées, notifications terminées, entrées d'audit, réponses et questions éligibles ([SqliteRetentionStore.cs](src/RustkinsDiscordBot.Infrastructure/Retention/SqliteRetentionStore.cs#L51), [SqliteRetentionStore.cs](src/RustkinsDiscordBot.Infrastructure/Retention/SqliteRetentionStore.cs#L63), [SqliteRetentionStore.cs](src/RustkinsDiscordBot.Infrastructure/Retention/SqliteRetentionStore.cs#L107), [SqliteRetentionStore.cs](src/RustkinsDiscordBot.Infrastructure/Retention/SqliteRetentionStore.cs#L111)). Les suppressions passent ensuite par le change tracker dans une transaction unique.

**Impact.** Le coût mémoire et la durée de verrouillage croissent avec l'historique. Une installation ancienne ou un afflux de webhooks peut rendre le nettoyage lent, grossir fortement le change tracker et prolonger la contention SQLite.

**Correction recommandée.** Pousser les dates de coupure dans les requêtes SQL et utiliser `ExecuteDeleteAsync` par lots lorsque les contraintes le permettent. Pour les règles corrélées, sélectionner seulement les clés expirées puis supprimer par lots bornés. Ajouter un test de volume et vérifier les plans/index sur `ReceivedAt`, `CreatedAt`, `OccurredAt` et les colonnes de fin de vie réellement requêtées.

### P2-11 — Le point d'activité n'est pas intégré à l'observabilité opérationnelle

**Constat.** `ActivityDigestRow` conserve le payload et deux dates de publication, sans nombre de tentatives, prochaine échéance ni dernière erreur ([ActivityDigestRow.cs](src/RustkinsDiscordBot.Infrastructure/Persistence/Entities/ActivityDigestRow.cs#L3)). Le worker garde le dernier succès seulement en mémoire et, sur toute exception, journalise puis réessaie selon un délai fixe ([ActivityDigestWorker.cs](src/RustkinsDiscordBot.Api/Activities/ActivityDigestWorker.cs#L18), [ActivityDigestWorker.cs](src/RustkinsDiscordBot.Api/Activities/ActivityDigestWorker.cs#L42)). Les files exposées par `/internal/status` n'incluent ni le digest factuel ni la synthèse ([DurableQueueNames.cs](src/RustkinsDiscordBot.Application/Operations/DurableQueueNames.cs#L3)).

**Impact.** Une erreur permanente de parsing, de configuration métier, Discord ou Ollama produit une boucle de logs sans état consultable, alerte dédiée, échéance persistée ni commande de reprise ciblée. Après redémarrage, la date du dernier succès n'est connue qu'indirectement en relisant la ligne du jour.

**Correction recommandée.** Exposer au minimum la dernière tentative, la dernière erreur, la prochaine tentative et les dates de succès factuel/synthèse dans le statut interne. Persister la planification de retry ou intégrer ces deux publications au mécanisme de files existant, avec classification des erreurs et requeue administrative. Ne pas imposer une dead-letter courte à la synthèse si son indisponibilité ne doit pas bloquer le factuel.

### P2-12 — Le cahier des charges contredit la fonctionnalité Ollama livrée

**Constat.** Le cahier des charges affirme que le bot « n'exécute aucun modèle d'IA » ([01-cahier-des-charges.md](docs/01-cahier-des-charges.md#L21)), classe l'IA/LLM hébergé parmi les exclusions ([01-cahier-des-charges.md](docs/01-cahier-des-charges.md#L136)) et répète que le bot ne doit pas devenir un moteur d'IA ([01-cahier-des-charges.md](docs/01-cahier-des-charges.md#L443)). Le produit configure pourtant Ollama, l'active par défaut dans Compose et publie des synthèses générées ([compose.yaml](compose.yaml#L59), [HostActivityDigestServiceCollectionExtensions.cs](src/RustkinsDiscordBot.Api/Extensions/HostActivityDigestServiceCollectionExtensions.cs#L29)). Le README décrit correctement la nouvelle fonction, mais la source de vérité fonctionnelle n'a pas été révisée.

**Impact.** Il est impossible de décider objectivement si Ollama est conforme, hors périmètre ou soumis à des exigences supplémentaires de confidentialité, ressources, disponibilité et validation humaine. Les futurs audits et critères d'acceptation partent de règles contradictoires.

**Correction recommandée.** Faire acter la décision produit, puis mettre à jour le cahier des charges, son schéma d'architecture, les exclusions, la configuration minimale et les critères d'acceptation. Si la décision est de conserver l'interdiction, désactiver et retirer l'intégration ; si Ollama est accepté, préciser que les données envoyées sont les fiches d'activité, le modèle/localisation autorisés et le comportement attendu en panne.

## 5. Constats P3 — priorité faible

### P3-02 — La remédiation des chaînes magiques est incomplète et de nouveaux états ont été ajoutés sous forme de chaînes

**Constat.** Les états de question, de file durable et les types de notification CI/infrastructure disposent maintenant d'enums avec conversion explicite. En revanche :

- l'état d'une PR reste un `string` dans [PullRequestSnapshot.cs](src/RustkinsDiscordBot.Domain/PullRequests/PullRequestSnapshot.cs#L3) et [TrackedPullRequest.cs](src/RustkinsDiscordBot.Application/PullRequests/Models/TrackedPullRequest.cs#L3), puis `"open"`, `"closed"` et `"merged"` sont comparés dans Application et Infrastructure ;
- la conclusion d'un workflow reste un `string` dans [WorkflowRun.cs](src/RustkinsDiscordBot.Domain/ContinuousIntegration/WorkflowRun.cs#L3), avec `"failure"`/`"success"` répétés dans [WorkflowCursor.cs](src/RustkinsDiscordBot.Domain/ContinuousIntegration/WorkflowCursor.cs#L3) et [WorkflowCoordinator.cs](src/RustkinsDiscordBot.Application/ContinuousIntegration/WorkflowCoordinator.cs#L17) ;
- les nouveaux `ProjectActivity.Type` et `ProjectActivity.Status` sont des chaînes ([ProjectActivity.cs](src/RustkinsDiscordBot.Application/Activities/Models/ProjectActivity.cs#L3)), dont les valeurs sont dupliquées entre parser, règles d'activité, synthétiseur et formateur Discord.

Les chaînes présentes uniquement à la frontière JSON GitHub/Ollama ne sont pas un problème en elles-mêmes ; le défaut est leur propagation dans le modèle et les décisions métier.

**Impact.** Une nouvelle valeur fournisseur ou une faute de frappe reste compilable et peut être ignorée, mal classée ou provoquer une exception tardive dans la présentation. Les transitions et ensembles de valeurs valides ne sont toujours pas exprimés complètement par les types.

**Correction recommandée.** Introduire des types ciblés (`PullRequestState`, `WorkflowConclusion`, `ActivityStatus`, `ActivityType`) et convertir explicitement aux frontières GitHub/frontmatter/SQLite. Conserver les valeurs persistées actuelles pour éviter une migration inutile et ne pas créer de framework générique de workflow.

### P3-09 — L'image Ollama est flottante

**Constat.** Le Dockerfile du bot épingle désormais ses images .NET, mais les deux services Ollama utilisent par défaut `ollama/ollama:latest` ([compose.yaml](compose.yaml#L12), [compose.yaml](compose.yaml#L25)). Le modèle est également désigné par un tag (`qwen3:4b`) sans mécanisme de verrouillage ou de contrôle de digest.

**Impact.** Deux déploiements issus du même commit peuvent exécuter des binaires ou poids de modèle différents, modifier la qualité des synthèses ou casser le démarrage sans changement du dépôt. Le service `ollama-model` peut en outre télécharger une nouvelle variante lors d'une recréation.

**Correction recommandée.** Épingler l'image Ollama par version et idéalement par digest, documenter la procédure de mise à jour et vérifier le modèle attendu après téléchargement. Si Ollama expose un digest de modèle stable, le contrôler au démarrage ou dans une étape de déploiement, puis tester le couple image/modèle en CI ou dans une validation de préproduction.

## 6. Ordre de correction recommandé

1. Automatiser et tester la sauvegarde/restauration SQLite.
2. Décider et documenter le périmètre Ollama avant d'étendre cette fonctionnalité.
3. Rendre le point d'activité observable et récupérable comme les autres traitements différés.
4. Borner les purges et renforcer les tests des adaptateurs Discord.
5. Terminer le typage des états métier et épingler la chaîne Ollama.

## 7. Critères de sortie proposés

- une sauvegarde automatique fraîche est restaurée avec succès dans un volume isolé ;
- les purges ne matérialisent plus les historiques complets et sont validées sur un volume représentatif ;
- l'état du digest factuel et de la synthèse est visible avec dernière erreur et prochaine tentative ;
- le cahier des charges et l'implémentation prennent la même décision sur Ollama ;
- les appels Discord critiques disposent de tests d'adaptateur ciblés ;
- aucune décision métier PR, CI ou activité ne dépend directement d'une chaîne libre ;
- image et modèle Ollama déployés sont identifiables et reproductibles.
