# Recette de la réécriture Rust

Essais locaux du 15 décembre 2026 à partir de la [référence .NET après la PR #27](https://github.com/Rustkins-Project/RustkinsDiscordBot/commit/fd27369299dc10834a7f47fe7180f7c61982842f). La [matrice de parité](04-registre-tests-rust.md) contient les liens vers les deux suites.

## Résultats

| Contrôle | Constat |
|---|---|
| Référence .NET | 82 cas unitaires et 62 cas d’intégration réussis |
| Rust | 136 tests autonomes réussis et 1 test supplémentaire avec le client Python de RustkinsSkills |
| Correspondances | Les 144 scénarios initiaux sont répartis sur 125 tests Rust. Certains tests couvrent plusieurs étapes d’une même séquence |
| Couverture globale | 90,02 % des lignes et 80,41 % des branches |
| Serveur, Discord et tâches | 88,47 % des lignes et 77,87 % des branches |
| Qualité | Formatage, Clippy avec avertissements bloquants et compilation Release réussis |
| SQLite | Migration répétée, refus d’une base EF, conservation des instants après réouverture, sauvegarde et restauration sur fichier isolé, intégrité, reprise des files et suppression atomique |
| Conteneur | Image construite, utilisateur non privilégié, migrations, démarrage sans Gateway, sonde et arrêt SIGTERM vérifiés sans accès réseau externe |
| Compose | Structure validée avec une configuration fictive. Le volume `bot-rust-data` est commun à `migrate` et `bot` |

La mesure des lignes utilise Rust 1.100.1. La couverture des branches utilise la version expérimentale de l’instrumentation sur `nightly-2026-11-25`. Les deux mesures emploient `cargo-llvm-cov` 0.9.4. Le [script de contrôle](../scripts/verify-coverage.py) précise les fichiers inclus dans le périmètre de l’hôte. Les mesures de la version C# et de Rust utilisent des outils différents.

## Comparaison des exécutables

Les deux exécutables Release ont été lancés séparément sur la boucle locale avec deux bases temporaires migrées, des identités fictives et la Gateway désactivée. Les 29 requêtes couvrent les sept routes publiques ou privées. Les UUID générés, identifiants de trace et horodatages ont été normalisés.

- Les deux versions rendent les mêmes codes sur 28 cas sur 29 et les mêmes corps normalisés sur 27 cas sur 29. Les sept files hors activité conservent la valeur initiale historique de `lastSucceededAt` au 1er janvier de l’an 1, jusqu’au premier succès.
- Un corps de question dépassant 16 384 octets reçoit désormais `413 payload_too_large`, comme prévu au plan. La référence a renvoyé `500 unexpected_error`.
- Un JSON mal formé reçoit toujours `422 invalid_question`. Le détail textuel du parseur est remplacé par un diagnostic générique pour le champ `$`.
- La réparation d’un post de question conserve le lien du message validé dans son fil d’origine. Le lien du fil de discussion suit le post recréé. Le test `repair_thread_deleted_during_answer_notice` vérifie également la disparition du fil entre la modification du premier message et l’envoi de l’avis de validation.
- Le test `verification_keeps_all_lines_after_the_last_marker` contrôle la conservation des vérifications sur plusieurs lignes dans les fiches d’activité.
- La reprise des bilans en retard s’effectue par lots de 20 dates par file et par minute. Si GitHub retourne une page de contrôles incomplète, le bot évite de publier un état de PR partiel.

## Reproduire les contrôles

Depuis le dépôt, avec Python 3, OpenSSL, Docker et rustup disponibles, exécuter les commandes du [README](../README.md#développement), puis les contrôles ci-dessous. Les tests de serveurs simulés nécessitent des ports disponibles sur la boucle locale.

```sh
cargo test --locked --all-targets > tests.log
python3 scripts/verify-parity.py tests.log
cargo test --locked --lib questions::tests::rustkins_skills_client -- --ignored --exact
docker build -t rustkins-discord-bot:ci .
scripts/test-image.sh
```

Le test Skills lance le vrai script Python dans un répertoire utilisateur temporaire. Il simule une réponse perdue après enregistrement, réessaie avec la même clé, relit la question, simule une validation humaine et relance le serveur sur la même base. La réponse finale vérifie le texte UTF-8 ainsi que les deux identités distinctes. Les contrôles de couverture sont reproductibles avec les étapes de la [CI](../.github/workflows/ci.yml).

## Avant une utilisation réelle

Les appels Discord, GitHub App et Ollama des tests utilisent des doubles locaux. Un essai connecté reste à réaliser avec des identifiants et un serveur d’essai dédiés.

1. Démarrer le bot sur un volume neuf et vérifier l’inscription de « Valider comme réponse ». Créer une question par Skills, valider une réponse sur Discord puis la relire.
2. Livrer une PR depuis un dépôt d’essai. Archiver le fil puis changer le titre pour vérifier sa réouverture. Déclencher un échec CI suivi d’un succès. Tester les seuils de monitoring avec un runner dédié si disponible.
3. Publier des fiches fictives. Vérifier les faits avec Ollama arrêté, puis initialiser le modèle épinglé, contrôler son empreinte et vérifier que seule la synthèse est reprise.
4. Contrôler les neuf files et le rejeu privé. Sauvegarder la base via l’API de sauvegarde SQLite ou bot arrêté. Restaurer sur un autre volume isolé et vérifier `PRAGMA integrity_check` et la sonde de disponibilité avant utilisation.

Pour revenir à la version précédente, arrêter le processus Rust, conserver son volume et relancer le tag `legacy-dotnet` avec sa propre base. Les écritures Rust ne sont pas transférées dans la base historique. Éviter deux consommateurs simultanés des mêmes webhooks et forums.
