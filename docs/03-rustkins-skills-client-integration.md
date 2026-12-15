# Intégration de RustkinsSkills avec les questions du Discord Bot

Le skill [`rustkins-ask-team`](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/skills/rustkins-ask-team/SKILL.md) continue d’utiliser les routes D2 du bot Rust. Le [module HTTP des questions](../src/questions/api.rs) définit les requêtes et réponses. Le [module métier](../src/questions.rs) gère l’idempotence et la validation. Le [guide du client](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/skills/rustkins-ask-team/references/questions-workflow.md) décrit le parcours de l’agent.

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

Envoyer le POST en JSON UTF-8 avec `Content-Type: application/json`. Les noms de champs restent en `snake_case`. L’exemple ci-dessous utilise une clé fictive.

```json
{
  "idempotency_key": "550e8400-e29b-41d4-a716-446655440000",
  "title": "Choix technique à arbitrer",
  "question": "Quelle stratégie valide-t-on pour la reprise après crash ?",
  "context": "La publication peut être interrompue après son acceptation par Discord.",
  "references": [
    {"label": "PR", "url": "https://github.com/Rustkins-Project/RustkinsSkills/pulls"}
  ]
}
```

Le corps entier est limité à 16 384 octets. Les limites des champs texte sont exprimées en unités UTF-16 afin de conserver le décompte du contrat historique. Une lettre accentuée précomposée occupe une unité et un emoji comme 🦀 en occupe deux.

| Champ | Règle |
|---|---|
| `idempotency_key` | UUID différent de l’UUID nul, stable pour chaque nouvelle tentative du même envoi |
| `title` | Texte non blanc, 150 unités maximum |
| `question` | Texte non blanc, 4 000 unités maximum |
| `context` | Texte non blanc, 2 000 unités maximum |
| `references` | Tableau obligatoire, éventuellement vide, de 10 éléments maximum |
| `references[].label` | Texte non blanc, 100 unités maximum |
| `references[].url` | URL HTTPS absolue de 500 unités maximum |

Le bot déduit l’auteur du jeton et crée un `question_id` indépendant de la clé d’envoi. Le POST et le GET renvoient le même format de réponse. Voici l’état d’une question enregistrée avant sa publication dans Discord.

```json
{
  "question_id": "cbcd14fc-f724-4f4f-b204-0f37745d9686",
  "status": "pending",
  "publication_status": "pending",
  "discord_thread_url": null,
  "answer": null
}
```

**Conserver le `question_id` retourné par le bot** pour les lectures ultérieures. Un nouveau POST avec la même clé, le même propriétaire et les mêmes données renvoie `202` et le même identifiant. Le serveur compare les valeurs avant suppression des espaces en bordure des textes. L’ordre des propriétés JSON est sans effet. Modifier le contenu ou réordonner les références avec la même clé provoque un conflit.

Le statut métier `status` vaut `pending` ou `answered`. Le champ `publication_status` suit séparément la publication Discord et prend les valeurs `pending`, `published` ou `failed`. Un échec de publication ne constitue jamais une décision.

Après validation explicite, `answer` contient le texte exact `content`, le lien `discord_message_url`, les identifiants Discord de l’auteur `answered_by_discord_id` et du validateur `validated_by_discord_id` sous forme de chaînes, et l’horodatage `validated_at` avec son décalage UTC.

**Le lien du message validé est figé au moment de la validation.** Si le bot répare la publication en recréant le post dans un autre forum, `discord_thread_url` désigne le nouveau fil, tandis que `answer.discord_message_url` continue de désigner le message d’origine. Utiliser le lien fourni tel quel. Si le message disparaît de Discord, le texte enregistré reste la réponse de référence.

### Erreurs et reprises

Les erreurs de l’API privée utilisent `application/problem+json`. Le client peut exploiter `errorCode` et communiquer `traceId` pour identifier une erreur.

| HTTP | Code | Action du client |
|---|---|---|
| 401 | `unauthenticated` | Vérifier le jeton et le schéma Bearer |
| 403 | `forbidden` | Vérifier que le jeton appartient au rôle client IA |
| 404 | `question_not_found` | Vérifier l’UUID et le profil. Le serveur masque les questions d’un autre propriétaire |
| 409 | `idempotency_conflict` | Rétablir les données initiales ou préparer une nouvelle demande distincte |
| 413 | `payload_too_large` | Réduire la taille en octets du JSON |
| 415 | `unsupported_media_type` | Envoyer le type de contenu JSON |
| 422 | `invalid_question` | Corriger les champs indiqués dans `errors` |
| 429 | `rate_limited` | Respecter le nombre de secondes indiqué par `Retry-After` |
| 500 | `unexpected_error` | Reprendre après rétablissement du service avec la même clé |

Par défaut, le bot autorise 20 POST par fenêtre fixe d’une heure et par identité, y compris les nouvelles tentatives. Ce compteur est en mémoire. Les questions et leur clé d’idempotence sont conservées dans SQLite.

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

Les [tests du bot Rust](../src/questions/tests.rs) couvrent notamment les envois concurrents, le redémarrage, la validation explicite, la perte d’un accusé de réception et la réparation d’un post. Exécuter `cargo test --locked --lib questions::` à la racine du dépôt.

Pour la recette sur un serveur Discord d’essai, utiliser le client Skills sans modification. Publier une question de test, reprendre le même envoi après une perte de réponse HTTP et vérifier qu’un seul fil est créé. Faire valider un message par un second membre, relancer le client et comparer la réponse retournée avec le message original. Vérifier également qu’un autre propriétaire reçoit `404`. La recette historique du bot C# ne valide pas à elle seule le déploiement Rust.

## Références

- [Cahier des charges (D2)](01-cahier-des-charges.md)
- [Architecture et reprise durable](02-architecture.md)
- [RustkinsSkills — spécification ask-team](https://github.com/Rustkins-Project/RustkinsSkills/blob/main/docs/skills/rustkins-ask-team.md)
