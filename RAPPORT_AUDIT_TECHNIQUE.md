# Audit technique de RustkinsDiscordBot

Le [rapport du 6 novembre 2026](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/legacy-dotnet/RAPPORT_AUDIT_TECHNIQUE.md) porte sur l’implémentation .NET. Les sources et les tests cités dans ce rapport sont disponibles sous le tag `legacy-dotnet`.

Pour la version Rust, consulter le [rapport de recette](docs/05-recette-rust.md) et le [registre des tests](docs/04-registre-tests-rust.md). Ces vérifications fonctionnelles ne constituent pas un nouvel audit de sécurité.

## Sauvegarde SQLite

Une perte du volume `bot-rust-data` entraîne la perte des données qui n’ont pas été sauvegardées. La suite Rust vérifie la restauration d’une copie sur un fichier isolé. Les sauvegardes périodiques restent à organiser en exploitation. La [procédure du README](README.md) décrit les précautions à prendre.
