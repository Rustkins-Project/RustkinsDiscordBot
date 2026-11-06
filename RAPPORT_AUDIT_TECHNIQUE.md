# Audit technique de RustkinsDiscordBot — constats encore ouverts

**Date de la revue :** 6 novembre 2026
**Révision auditée :** `9f76d9cc8a7a519bfdf7e3ca379f09d6041f63bc` (`refactor/typed-domain-states`)
**Révision de l'audit précédent :** `8f7706e3447f9c6795fdc53b6fc3092b5c25cf54`

Ce document remplace l'état du 3 novembre 2026. Il ne conserve que les problèmes encore vérifiables dans le code actuel et les nouveaux écarts apparus depuis. Les anciens constats corrigés ont été retirés au lieu d'être conservés comme historique.

## 1. Résumé exécutif

La majorité des remédiations de l'audit précédent est effective : scans Discord bornés et annulables, références supprimées réparables, adaptateurs Discord isolés derrière une frontière REST et couverts par des tests ciblés, états métier PR/CI/activité typés avec conversions explicites, files SQLite indexées et interrogées en SQL, dead-letter visible et rejouable, erreurs HTTP homogènes, classification des pannes fournisseur, `TimeProvider`, cache GitHub App partagé, CI durcie et couverture désormais contrôlée.

Aucun P0 n'a été identifié. Le seul risque restant est la perte du fichier SQLite : le dépôt documente une sauvegarde manuelle, mais ne l'automatise ni ne vérifie sa restauration. La chaîne Ollama est désormais épinglée et le digest du modèle est vérifié après son téléchargement.

| Priorité | Signification | Nombre |
|---|---|---:|
| P0 | Critique : compromission ou perte de données imminente | 0 |
| P1 | Élevée : fiabilité, disponibilité ou récupération fortement affectée | 1 |
| P2 | Moyenne : sécurité en profondeur, exploitation, contrat ou robustesse | 0 |
| P3 | Faible : dette technique, maintenance et reproductibilité | 0 |

## 2. Vérifications exécutées

| Vérification | Résultat |
|---|---|
| `dotnet restore RustkinsDiscordBot.slnx --locked-mode` | Réussite |
| Build Release avec `--warnaserror` | Réussite, 0 avertissement |
| Tests unitaires | 74 réussis, 0 échec |
| Tests d'intégration | 61 réussis, 0 échec |
| `csharpier check .` | 247 fichiers conformes |
| `dotnet-ef migrations has-pending-model-changes` | Aucun changement de modèle en attente |
| Audit NuGet direct et transitif | Aucun package vulnérable signalé par NuGet le 5 novembre 2026 |
| Couverture fusionnée hors migrations générées | 87,3 % lignes, 70,6 % branches ; API : 79,8 % lignes et 64,5 % branches |
| Seuils de `scripts/verify-coverage.ps1` | Tous respectés |
| Construction Docker locale | Non exécutée : Docker n'est pas installé dans l'environnement de revue ; la CI construit l'image |

## 3. Constat P1 — priorité élevée

### P1-05 — La sauvegarde SQLite repose toujours sur une action humaine

**Constat.** Compose ne déclare qu'un volume persistant `bot-data` partagé par la migration et le bot ([compose.yaml](compose.yaml#L1)). La seule procédure se limite à « sauvegarder régulièrement » et à tester manuellement une restauration ([README.md](README.md#L105)). Il n'existe ni tâche de sauvegarde, ni stockage distinct, ni politique de rétention, ni contrôle de fraîcheur, ni test automatisé de restauration.

**Impact.** La perte ou la corruption du volume supprime les questions, réponses validées, états de notifications, synthèses d'activité et audits. `Retention__QuestionsDays=0` conserve en plus les questions sans limite par défaut, ce qui augmente la valeur du fichier unique.

**Correction recommandée.** Automatiser une sauvegarde cohérente (`sqlite3 .backup`, Litestream ou équivalent) vers un stockage distinct et chiffré. Définir RPO/RTO, rétention et alerte de fraîcheur, puis restaurer périodiquement une sauvegarde dans un volume isolé et vérifier migration, intégrité SQLite et `/health/ready`.

## 4. Ordre de correction recommandé

1. Automatiser et tester la sauvegarde/restauration SQLite.

## 5. Critères de sortie proposés

- une sauvegarde automatique fraîche est restaurée avec succès dans un volume isolé ;
