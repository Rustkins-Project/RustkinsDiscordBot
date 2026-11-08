# Intégration de RustkinsSkills avec les questions du Discord Bot

> **Statut :** contrat de l'intégration disponible entre le skill [`rustkins-ask-team`](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/skills/rustkins-ask-team/SKILL.md) et les routes D2 existantes. Une recette locale a publié une question et relu sa réponse validée par un membre de l'équipe ; les tests automatisés du client simulent les appels HTTP.
> Sources : `src/RustkinsDiscordBot.Api/Questions/QuestionsController.cs`, `docs/01-cahier-des-charges.md` et [guide du client](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/skills/rustkins-ask-team/references/questions-workflow.md).

## Frontière de responsabilités

- **RustkinsSkills** : décide quand demander l'avis humain, prépare le contexte, gère l'ID de question et reprend un échange dans une session ultérieure de Codex/Claude Code.
- **RustkinsDiscordBot** : authentifie le développeur depuis son token, enregistre la question, la publie sur Discord, conserve une réponse **explicitement validée par un membre** et expose son état.
- **RustkinsDocs** : source de vérité des ADR et conventions acceptées. Une réponse Discord validée peut justifier une **proposition d'ADR par PR**, mais n'accepte pas automatiquement cette ADR.
- **RustkinsActivity** : trace qu'une intervention est `blocked`, `paused` ou reprise, sans synchroniser d'état Azure.
- **Azure Boards et GitHub** : suivent leurs propres work items et PR ; **le bot n'intègre pas Azure DevOps**.

L'ancien RustkinsMCP n'est pas un client requis. Le skill utilise son client HTTP privé `questions.py`, pas un nouveau serveur, et `gh`/`az` restent les outils privilégiés pour les autres domaines.

## Routes D2 disponibles

| Opération | Route | Authentification | Succès |
| --- | --- | --- | --- |
| Créer/reprendre une question | `POST /internal/questions` | `Authorization: Bearer <token IA du développeur>` | HTTP `202 Accepted` |
| Relire l'état d'une question | `GET /internal/questions/{questionId}` | Même jeton propriétaire | HTTP `200 OK` |

Le corps JSON du POST suit le record `AskQuestionRequest` et le naming JSON public du serveur :

```json
{
  "idempotency_key": "550e8400-e29b-41d4-a716-446655440000",
  "title": "Choix technique à arbitrer",
  "question": "Quelle stratégie valide-t-on pour la reprise après crash ?",
  "context": "Résumé factuel, alternatives et raisons du blocage ; aucun secret.",
  "references": [
    {"label": "PR", "url": "https://github.com/Rustkins-Project/RustkinsSkills/pulls"}
  ]
}
```

Exemple indicatif : ne pas émettre une question réelle avec ce UUID ou une URL de référence arbitraire.

La réponse (noms des champs du contrat public C#) contient :

```json
{
  "question_id": "550e8400-e29b-41d4-a716-446655440000",
  "status": "pending",
  "publication_status": "pending",
  "discord_thread_url": null,
  "answer": null
}
```

Une question `answered` comporte un objet `answer` avec `content`, `discord_message_url`, `answered_by_discord_id`, `validated_by_discord_id` et `validated_at`. **Ne jamais supposer que `question_id` retourné est égal à `idempotency_key`** : ce sont deux identifiants différents.

Le statut métier est `pending` ou `answered`. Le statut de publication Discord est **distinct** : `pending` peut demeurer même si le client a reçu `202`. Le bot peut rencontrer un échec de publication ; ne pas interpréter cet échec comme une réponse à la question.

## Procédure de `rustkins-ask-team`

1. Chercher d'abord une décision existante dans RustkinsDocs et vérifier les faits dans Azure/GitHub ; éviter une question déjà résolue.
2. Définir une question courte, précise et contextualisée, avec références valides ; refuser les secrets, les transcripts complets et les informations personnelles superflues.
3. Écrire le titre, la question, le contexte et les références dans un fichier JSON UTF-8 hors dépôt, sans clé d'idempotence. `questions.py prepare --input <fichier>` génère et persiste **une** clé UUID par contenu et profil, sans conserver le texte ni le jeton.
4. Lancer `questions.py submit --input <même-fichier>` ; le client POST en JSON UTF-8, vérifie le code HTTP et conserve `question_id` avant d'annoncer que la question existe. Après timeout, reprendre avec le même fichier.
5. Si `pending` : afficher le lien Discord si disponible, la question en suspens et le moyen de relire plus tard ; aucune attente infinie et aucune reprise autonome de conversation.
6. Au prochain appel agent, `questions.py list` retrouve l'ID local, puis `questions.py get --question-id <UUID>` fait le GET ; seules les données `answer` d'une question réellement `answered` constituent une réponse **validée**. Distinguer l'auteur du message et le membre qui l'a validé.
7. Si la réponse change une décision durable : préparer document/ADR dans RustkinsDocs, demander la revue humaine appropriée.

## Résilience, permissions et sécurité

- En cas de timeout au POST, **réessayer avec le même `idempotency_key`**, jamais régénérer une question par défaut.
- En cas de GET `404` ou `403`, ne pas contourner l'identité du demandeur ni deviner des IDs ; rechercher l'état conservé puis signaler le refus.
- Respecter le rate limiting du POST, les erreurs `429`, `5xx`, la limite de taille de requête et les timeouts. Un `401` n'est pas un échec transitoire à cacher.
- Les jetons clients IA ne figurent pas dans le dépôt, `config.json` partagé, les arguments shell journalisés, les messages d'erreur, les PR ou les fiches d'Activity.
- L'API `/internal/*` reste privée derrière HTTPS en exploitation. Pour la recette locale seulement, le client accepte HTTP sur les adresses littérales `127.0.0.1` et `::1`, avec le bot lié à la boucle locale. Le jeton de service historique `/internal/status` **n'autorise pas les questions**.
- L'encodage JSON et les scripts clients préservent les accents français, l'apostrophe, les guillemets et les retours à la ligne (UTF-8, Windows et Linux).
- Le bot ne se charge pas d'actualiser automatiquement une Task Azure ni de réveiller une session d'agent. L'agent réévalue son blocage à la reprise.

## Vérifications de l'intégration

Les tests du client Skills couvrent la préparation, le retry après timeout avec la même clé, `pending` puis `answered`, la séparation par profil, le refus des réponses incomplètes, les erreurs d'authentification sans fuite du jeton et la restriction HTTP à la boucle locale. Les tests automatisés du bot couvrent son API et ses opérations durables séparément.

Une recette sur le bot local a confirmé la publication d'une question, sa validation humaine sur Discord et la lecture de la réponse `answered` par le client. Les autres cas de panne en conditions réelles (publication différée ou en erreur, `429`, indisponibilité réseau) restent à vérifier lors des essais opérationnels ; les tests simulés ne prouvent pas ces parcours distants.

## Références

- [Cahier des charges (D2)](01-cahier-des-charges.md)
- [Architecture et reprise durable](02-architecture.md)
- [RustkinsSkills — spécification ask-team](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/docs/skills/rustkins-ask-team.md)
