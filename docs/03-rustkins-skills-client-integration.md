# Intégration de RustkinsSkills avec les questions du Discord Bot

> **Statut :** contrat documentaire pour le futur skill `rustkins-ask-team` ; les routes D2 décrites ici **existent déjà**. Aucun nouvel endpoint n'est requis pour le premier lot.
> Source : `src/RustkinsDiscordBot.Api/Questions/QuestionsController.cs` et `docs/01-cahier-des-charges.md`.

## Frontière de responsabilités

- **RustkinsSkills** : décide quand demander l'avis humain, prépare le contexte, gère l'ID de question et reprend un échange dans une session ultérieure de Codex/Claude Code.
- **RustkinsDiscordBot** : authentifie le développeur depuis son token, enregistre la question, la publie sur Discord, conserve une réponse **explicitement validée par un membre** et expose son état.
- **RustkinsDocs** : source de vérité des ADR et conventions acceptées. Une réponse Discord validée peut justifier une **proposition d'ADR par PR**, mais n'accepte pas automatiquement cette ADR.
- **RustkinsActivity** : trace qu'une intervention est `blocked`, `paused` ou reprise, sans synchroniser d'état Azure.
- **Azure Boards et GitHub** : suivent leurs propres work items et PR ; **le bot n'intègre pas Azure DevOps**.

L'ancien RustkinsMCP n'est pas un client requis. Le skill utilise une petite intégration HTTP privée, pas un nouveau serveur, et `gh`/`az` restent les outils privilégiés pour les autres domaines.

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
3. Générer **une** clé UUID d'idempotence par question logique ; persister localement cette clé et l'ID retourné, avec contexte minimal permettant la reprise, dans un répertoire hors Git.
4. POST en JSON UTF-8 ; vérifier le code HTTP et conserver `question_id` avant d'annoncer que la question existe.
5. Si `pending` : afficher le lien Discord si disponible, la question en suspens et le moyen de relire plus tard ; aucune attente infinie et aucune reprise autonome de conversation.
6. Au prochain appel agent, GET avec `question_id` ; seules les données `answer` d'une question réellement `answered` constituent une réponse **validée**. Distinguer l'auteur du message et le membre qui l'a validé.
7. Si la réponse change une décision durable : préparer document/ADR dans RustkinsDocs, demander la revue humaine appropriée.

## Résilience, permissions et sécurité

- En cas de timeout au POST, **réessayer avec le même `idempotency_key`**, jamais régénérer une question par défaut.
- En cas de GET `404` ou `403`, ne pas contourner l'identité du demandeur ni deviner des IDs ; rechercher l'état conservé puis signaler le refus.
- Respecter le rate limiting du POST, les erreurs `429`, `5xx`, la limite de taille de requête et les timeouts. Un `401` n'est pas un échec transitoire à cacher.
- Les jetons clients IA ne figurent pas dans le dépôt, `config.json` partagé, les arguments shell journalisés, les messages d'erreur, les PR ou les fiches d'Activity.
- L'API `/internal/*` reste privée derrière HTTPS. Le jeton de service historique `/internal/status` **n'autorise pas les questions**.
- L'encodage JSON et les scripts clients préservent les accents français, l'apostrophe, les guillemets et les retours à la ligne (UTF-8, Windows et Linux).
- Le bot ne se charge pas d'actualiser automatiquement une Task Azure ni de réveiller une session d'agent. L'agent réévalue son blocage à la reprise.

## Tests d'intégration à prévoir côté Skills

- POST réussi + GET `pending`.
- Réessai d'un POST avec **le même** UUID après perte d'accusé de réception → aucune question en double.
- GET `answered` avec contenu exact, validateur et lien Discord.
- Distinction `question_id` / `idempotency_key`, identité du demandeur, refus 401/403/404.
- Publication Discord différée ou en erreur, 429 et indisponibilité réseau.
- Texte long multiligne en français sans corruption et absence de secrets dans les logs.

## Références

- [Cahier des charges (D2)](01-cahier-des-charges.md)
- [Architecture et reprise durable](02-architecture.md)
- [RustkinsSkills — spécification ask-team](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/docs/skills/rustkins-ask-team.md)
