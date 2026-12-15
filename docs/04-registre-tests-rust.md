# Registre de parité des tests .NET vers Rust

[Plan de réécriture](04-plan-reecriture-rust.md) · [Version .NET de référence](https://github.com/Rustkins-Project/RustkinsDiscordBot/tree/fd27369299dc10834a7f47fe7180f7c61982842f)

Le 15 décembre 2026, les rapports TRX de la compilation Release comptent **144 cas réussis**, dont 82 unitaires (U) et 62 d’intégration (I). Aucun échec ni cas ignoré. Les liens ouvrent les méthodes d’origine au commit de référence, y compris les deux variantes de chacun des deux tests paramétrés.

## Utilisation pendant la réécriture

- Une case vide indique qu’il reste à prouver la parité en Rust. Chaque cas est rattaché à un lot principal, même quand il traverse plusieurs modules.
- Ajouter le chemin du test Rust et son nom en fin de ligne, puis cocher après passage en CI. Un test paramétré peut couvrir plusieurs lignes si chaque variante est identifiable. Conserver les identifiants de ce registre.
- Pour un détail propre à .NET, consigner le remplacement et le comportement testé. Les deux conversions historiques de dates par EF Core deviennent des tests de conservation des instants UTC et des échéances dans SQLite avec SQLx si le démarrage sur base neuve est retenu.
- Les tests des adaptateurs NetCord doivent exercer les requêtes et décisions de l’adaptateur Serenity. Garder les deux états du fil, les permissions et les limites de lecture.
- Compléter cette liste avec les essais de panne et la recette manuelle du plan. La suite actuelle utilise des intégrations simulées.

| Lot | Périmètre | U | I | Total |
|---|---|---:|---:|---:|
| P01 | Socle, identité et santé | 7 | 2 | 9 |
| P02 | SQLite, files et administration | 4 | 13 | 17 |
| P03 | Forums et interactions | 16 | 0 | 16 |
| P04 | Questions et réponses | 16 | 4 | 20 |
| P05 | GitHub App et webhooks | 0 | 5 | 5 |
| P06 | Suivi des PR et rappels | 11 | 6 | 17 |
| P07 | Alertes CI | 4 | 6 | 10 |
| P08 | Runners et jobs | 6 | 9 | 15 |
| P09 | Journal et point factuel | 11 | 3 | 14 |
| P10 | Synthèse locale | 7 | 6 | 13 |
| P11 | Rétention et maintenance | 0 | 8 | 8 |
| **Total** | | **82** | **62** | **144** |

## P01 — Socle, identité et santé

Ce lot cible les modules `config`, `domain`, `http::health`.

### HealthEndpointTests

- [ ] P01-I01 [`Readiness_MigrationNotApplied_ReturnsUnavailableThenReady`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/HealthEndpointTests.cs#L11)

### OpenApiTests

- [ ] P01-I02 [`OpenApi_DevelopmentDocument_DescribesInternalStatus`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/OpenApiTests.cs#L9)

### BusinessStateTests

- [ ] P01-U03 [`ActivityJson_PreservesExistingStringValues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L43)
- [ ] P01-U04 [`PersistedValues_RoundTripThroughExplicitConversions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L11)
- [ ] P01-U05 [`UnknownValues_AreRejectedAtBoundaries`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L33)

### ContainerHealthCheckTests

- [ ] P01-U06 [`ReadyEndpointFailure_ReturnsOne`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Http/ContainerHealthCheckTests.cs#L18)
- [ ] P01-U07 [`ReadyEndpointSuccess_ReturnsZero`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Http/ContainerHealthCheckTests.cs#L9)

### TeamDirectoryTests

- [ ] P01-U08 [`TeamDirectory_ConfiguredMember_MapsLoginAndAllowsValidation`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Team/TeamDirectoryTests.cs#L20)
- [ ] P01-U09 [`TeamDirectory_DuplicateLogin_RejectsConfiguration`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Team/TeamDirectoryTests.cs#L8)

## P02 — SQLite, files et administration

Ce lot cible les modules `storage`, `jobs::retry`, `http::status`.

### DurableQueueOperationsTests

- [ ] P02-I01 [`DeterministicFailureMovesDirectlyToDeadLetter`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L201)
- [ ] P02-I02 [`FifthFailureSignalsTheDeadLetterTransition`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L174)
- [ ] P02-I03 [`StatusesExposeFailedBacklogsAndRequeueIsIdempotentForEveryQueue`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L13)
- [ ] P02-I04 [`SuccessfulCompletionUpdatesTheQueueCheckpoint`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L144)
- [ ] P02-I05 [`TransientFailureHonorsRetryNotBefore`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L235)

### DurableQueueQueryTests

- [ ] P02-I06 [`Migration_PreservesExistingTextDeadlinesAsEpochValues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L100)
- [ ] P02-I07 [`PullRequestQueue_FiltersOrdersAndLimitsDueRows`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L13)
- [ ] P02-I08 [`QueuePlans_UseCompositeStateAndDeadlineIndexes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L40)

### InternalStatusEndpointTests

- [ ] P02-I09 [`InternalStatus_AiClientCredentials_ReturnForbiddenProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L67)
- [ ] P02-I10 [`InternalStatus_InvalidCredentials_ReturnsUnauthorizedProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L20)
- [ ] P02-I11 [`InternalStatus_RequeueFailedQueue_IsAuthenticatedAndIdempotent`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L104)
- [ ] P02-I12 [`InternalStatus_RequeueWithAiClientCredentials_ReturnsForbiddenProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L84)
- [ ] P02-I13 [`InternalStatus_ValidCredentials_ReturnsConfiguredTeamCount`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L39)

### ProviderFailureClassifierTests

- [ ] P02-U14 [`DiscordForbidden_IsDeterministic`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L11)
- [ ] P02-U15 [`GitHubRateLimit_IsTransientAndPreservesRetryAfter`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L27)
- [ ] P02-U16 [`GitHubRateLimitedForbidden_IsTransient`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L41)
- [ ] P02-U17 [`NetworkFailure_IsTransientWithStableCode`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L60)

## P03 — Forums et interactions

Ce lot cible les modules `discord::forums`, `discord::gateway`, `discord::text`.

### DiscordMessageReconcilerTests

- [ ] P03-U01 [`Cancellation_StopsEnumeration`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L128)
- [ ] P03-U02 [`DiscordBoundary_UsesBoundedPageSizeAndCachesBotIdentity`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L40)
- [ ] P03-U03 [`ForumPost_IsMatchedByNameAndBotOwnedStarterMessage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L10)
- [ ] P03-U04 [`MarkerAfterMoreThanOnePage_IsFoundWithinBound`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L60)
- [ ] P03-U05 [`MarkerBeyondMaximumPages_IsNotRead`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L78)
- [ ] P03-U06 [`MessagesOlderThanOperationWindow_AreNotReadFurther`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L105)

### DiscordReferenceRepairTests

- [ ] P03-U07 [`DeletedMessage_RecreatesAndReturnsNewReference`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L10)
- [ ] P03-U08 [`DeletedOrChangedChannel_RecreatesInConfiguredChannel`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L28)
- [ ] P03-U09 [`TemporaryPermissionLoss_DoesNotInvalidateReference`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L46)

### DiscordTextTests

- [ ] P03-U10 [`Sanitize_EscapesUntrustedMarkdownMentionsAndSpoilers`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L9)
- [ ] P03-U11 [`Sanitize_TruncatesAtGraphemeBoundaryWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L23)
- [ ] P03-U12 [`Truncate_DoesNotSplitEmojiOrCombiningSequence`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L33)

### ForumPostNameTests

- [ ] P03-U13 [`LongTitle_KeepsMarkerAndValidUnicodeWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/ForumPostNameTests.cs#L8)

### NetCordDiscordRestClientTests

- [ ] P03-U14 [`ModifyMessage_UnarchivesThreadOnlyWhenNeeded(archived: False)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/NetCordDiscordRestClientTests.cs#L13)
- [ ] P03-U15 [`ModifyMessage_UnarchivesThreadOnlyWhenNeeded(archived: True)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/NetCordDiscordRestClientTests.cs#L13)

### QuestionCommandRegistrarTests

- [ ] P03-U16 [`GatewayDisabled_DoesNotCallDiscord`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/QuestionCommandRegistrarTests.cs#L10)

## P04 — Questions et réponses

Ce lot cible les modules `questions`, `http::questions`, `discord::answers`.

### QuestionEndpointTests

- [ ] P04-I01 [`Questions_DirectAiClient_IsIdempotentAndReturnsValidatedAnswer`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/QuestionEndpointTests.cs#L20)
- [ ] P04-I02 [`Questions_RateLimit_ReturnsExplicit429`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/QuestionEndpointTests.cs#L169)

### QuestionWorkflowTests

- [ ] P04-I03 [`PendingPublicationAndAnswerNotice_ResumeAcrossContexts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Questions/QuestionWorkflowTests.cs#L56)
- [ ] P04-I04 [`Workflow_UsesInjectedTimeForCreatedAndValidatedInstants`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Questions/QuestionWorkflowTests.cs#L15)

### AnswerInteractionHandlerTests

- [ ] P04-U05 [`KnownCommand_ValidatesTheSelectedAnswer`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L18)
- [ ] P04-U06 [`UnauthorizedValidator_GetsARefusalAndIsAudited`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L48)
- [ ] P04-U07 [`UnrelatedCommand_IsIgnoredWithoutAcknowledgement`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L73)
- [ ] P04-U08 [`WorkflowFailure_IsConvertedToAnEphemeralError`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L61)
- [ ] P04-U09 [`WrongGuildOrChannel_IsRejectedBeforeResolvingTheWorkflow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L34)

### DiscordQuestionMessagesTests

- [ ] P04-U10 [`AnswerInOldChannel_IsRecreatedInConfiguredForum`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L154)
- [ ] P04-U11 [`DeletedAnsweredMessage_IsRepublishedWithAnswerNotice`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L129)
- [ ] P04-U12 [`ExistingPost_IsRecoveredAfterCreateResponseWasLost`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L68)
- [ ] P04-U13 [`ForbiddenAnsweredMessage_IsNotRepublished`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L176)
- [ ] P04-U14 [`LongQuestion_IsPublishedLosslesslyInBoundedThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L17)
- [ ] P04-U15 [`Publish_CreatesForumPostAndUsesItsThread`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L50)
- [ ] P04-U16 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L204)
- [ ] P04-U17 [`RetryAfterExternalSuccess_DoesNotDuplicateQuestionOrThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L92)
- [ ] P04-U18 [`ShortQuestion_DoesNotAddThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L42)

### QuestionWorkerTests

- [ ] P04-U19 [`ProcessAsync_PublishesQuestionsAndAnswerNotices`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/QuestionWorkerTests.cs#L16)
- [ ] P04-U20 [`ProcessAsync_RecordsEachProviderFailureAndContinues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/QuestionWorkerTests.cs#L41)

## P05 — GitHub App et webhooks

Ce lot cible les modules `github::auth`, `http::webhook`.

### GitHubApiClientRateLimitTests

- [ ] P05-I01 [`ForbiddenPermissionError_DoesNotBecomeRateLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubApiClientRateLimitTests.cs#L27)
- [ ] P05-I02 [`ForbiddenPrimaryRateLimit_PreservesResetDeadline`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubApiClientRateLimitTests.cs#L13)

### GitHubInstallationTokenProviderTests

- [ ] P05-I03 [`MultipleClientsShareOneRefreshAndDoNotRereadPemWhileTokenIsValid`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubInstallationTokenProviderTests.cs#L12)

### GitHubWebhookTests

- [ ] P05-I04 [`GitHubWebhook_RequiresSignatureAndDeduplicatesDelivery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/GitHubWebhookTests.cs#L14)
- [ ] P05-I05 [`GitHubWebhook_WorkflowRun_QueuesOnlyCompletedAllowedDelivery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/GitHubWebhookTests.cs#L67)

## P06 — Suivi des PR et rappels

Ce lot cible les modules `pull_requests`, `github::pull_requests`.

### GitHubPullRequestSourceTests

- [ ] P06-I01 [`GetAsync_AggregatesChecksAcrossAllPages`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubPullRequestSourceTests.cs#L15)
- [ ] P06-I02 [`GetAsync_RejectsReviewHistoryBeyondSupportedLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubPullRequestSourceTests.cs#L33)

### PullRequestWorkflowTests

- [ ] P06-I03 [`Delivery_DuplicateIsIgnoredAndPendingSurvivesNewContext`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L17)
- [ ] P06-I04 [`Reminder_OnlyOpenRequestedReviewAndRetriesDurably`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L73)
- [ ] P06-I05 [`Reminder_TeamReviewRequestIsActionable`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L116)
- [ ] P06-I06 [`Synchronize_UpdatesSameMessageAndPreservesReminderCounters`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L38)

### DiscordPullRequestMessagesTests

- [ ] P06-U07 [`DeletedReference_UsesExistingReconciledMessage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L78)
- [ ] P06-U08 [`ExistingReference_ModifiesMessageWithoutScanningHistory`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L34)
- [ ] P06-U09 [`ExistingReminderMarker_PreventsDuplicateSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L162)
- [ ] P06-U10 [`ForbiddenReference_IsNotTreatedAsDeleted`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L110)
- [ ] P06-U11 [`NewPullRequest_CreatesForumPostWithOnlyRequestedMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L19)
- [ ] P06-U12 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L138)
- [ ] P06-U13 [`ReferenceInOldChannel_IsRecreatedInConfiguredForum`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L58)

### PullRequestMessageTests

- [ ] P06-U14 [`MessageContent_EscapesUntrustedGitHubMarkdown`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/PullRequests/PullRequestMessageTests.cs#L40)
- [ ] P06-U15 [`MessageMarker_IgnoresMarkerEmbeddedInAnotherPullRequest`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/PullRequests/PullRequestMessageTests.cs#L13)

### PullRequestWorkerTests

- [ ] P06-U16 [`ProcessAsync_ClassifiesFailuresAndContinuesTheCycle`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/PullRequestWorkerTests.cs#L42)
- [ ] P06-U17 [`ProcessAsync_CompletesDeliveriesAndReminderOutbox`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/PullRequestWorkerTests.cs#L20)

## P07 — Alertes CI

Ce lot cible les modules `ci`, `github::actions`.

### GitHubWorkflowJobsTests

- [ ] P07-I01 [`FailedJobs_UsesExactAttemptAndAllPagesWithoutLogs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubWorkflowJobsTests.cs#L16)

### WorkflowNotificationTests

- [ ] P07-I02 [`DiscordMarker_ReconcilesUnconfirmedFailureAndRecoveryBeforeOppositeTransition`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L99)
- [ ] P07-I03 [`FirstFailureAndRecovery_AreDurableAndIgnoreDuplicateOrOlderRuns`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L15)
- [ ] P07-I04 [`ObsoleteFailure_SkipsGitHubJobLookup`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L64)
- [ ] P07-I05 [`QueuedNewerSuccess_HoldsUnsentFailureUntilTransitionIsApplied`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L83)
- [ ] P07-I06 [`UnsentFailureAndCancelledRun_DoNotCreateFalseRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L44)

### DiscordForumPublicationTests

- [ ] P07-U07 [`WorkflowNotification_CreatesForumPostOnlyOnce`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordForumPublicationTests.cs#L15)

### DiscordWorkflowMessageFormatterTests

- [ ] P07-U08 [`DiscordMessage_ContainsJobNamesAndLinkWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/ContinuousIntegration/DiscordWorkflowMessageFormatterTests.cs#L10)

### WorkflowWorkerTests

- [ ] P07-U09 [`ProcessAsync_AppliesDeliveriesAndSendsNotifications`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/WorkflowWorkerTests.cs#L14)
- [ ] P07-U10 [`ProcessAsync_DeadLettersIndependentFailuresAndFinishesTheCycle`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/WorkflowWorkerTests.cs#L34)

## P08 — Runners et jobs

Ce lot cible les modules `monitoring`, `github::monitoring`.

### GitHubMonitoringSourceTests

- [ ] P08-I01 [`Source_ReadsOnlyConfiguredRunnerAndQueuedJobsWithoutLogs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubMonitoringSourceTests.cs#L14)

### MonitoringTests

- [ ] P08-I02 [`DiscordMarker_ReconcilesLostAcknowledgementBeforeRunnerRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L160)
- [ ] P08-I03 [`DiscordMarker_ReconcilesQueuedJobBeforeResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L187)
- [ ] P08-I04 [`QueuedJob_AlertsOncePerEpisodeAndCanReportResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L82)
- [ ] P08-I05 [`QueuedJob_RequeueCancelsUnsentResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L134)
- [ ] P08-I06 [`QueuedJob_UnpublishedAlertIsCancelledWhenJobDisappears`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L111)
- [ ] P08-I07 [`Runner_AlertsAfterTwoOfflineChecksAndOnceOnRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L16)
- [ ] P08-I08 [`Runner_NewOfflineEpisode_CancelsUnsentRecoveryRetry`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L53)
- [ ] P08-I09 [`Runner_RecoveryBeforeAlertPublication_CancelsOfflineAlert`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L39)

### DiscordInfrastructureMessagesTests

- [ ] P08-U10 [`ExistingMarker_PreventsDuplicateSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L17)
- [ ] P08-U11 [`Forbidden_IsPropagatedWithoutRetryingSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L79)
- [ ] P08-U12 [`MissingMarker_SendsSanitizedNotificationWithoutMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L40)
- [ ] P08-U13 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L55)

### MonitoringWorkerTests

- [ ] P08-U14 [`ProcessAsync_IsolatesSourcesAndClassifiesNotificationFailures`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/MonitoringWorkerTests.cs#L32)
- [ ] P08-U15 [`ProcessAsync_ObservesAllTargetsAndSendsPendingNotifications`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/MonitoringWorkerTests.cs#L16)

## P09 — Journal et point factuel

Ce lot cible les modules `activity`, `github::activity`, `jobs::schedule`.

### GitHubProjectActivitySourceTests

- [ ] P09-I01 [`GitHubSource_ReadsMarkdownActivityFrontmatterFromRepositoryTree`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubProjectActivitySourceTests.cs#L14)

### SqliteActivityDigestStoreTests

- [ ] P09-I02 [`SqliteStore_PersistsRetryScheduleAndKeepsTransientSummaryFailuresPending`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Activities/SqliteActivityDigestStoreTests.cs#L54)
- [ ] P09-I03 [`SqliteStore_PersistsTheExactSnapshotAndPublicationState`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Activities/SqliteActivityDigestStoreTests.cs#L14)

### ActivityDigestCoordinatorTests

- [ ] P09-U04 [`Coordinator_KeepsActiveAndRecentlyFinishedActivities`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L12)
- [ ] P09-U05 [`Coordinator_RetriesThePersistedSnapshotAndSkipsPublishedDigest`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L75)
- [ ] P09-U06 [`Coordinator_UsesTheSameNineToNineWindowForUpdatedActivities`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L40)

### ActivityDigestWorkerTests

- [ ] P09-U07 [`ProcessAsync_PersistsTheClassifiedFailureForTheDueStage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L66)
- [ ] P09-U08 [`ProcessAsync_PublishesHistoricalRequeuedWorkBeforeTodaysSchedule`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L92)
- [ ] P09-U09 [`ProcessAsync_PublishesTheConfiguredLocalWindow(recentHours: 24, startUtcHour: 8)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L17)
- [ ] P09-U10 [`ProcessAsync_PublishesTheConfiguredLocalWindow(recentHours: 6, startUtcHour: 2)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L17)

### DailyActivityScheduleTests

- [ ] P09-U11 [`Schedule_UsesConfiguredParisLocalTimeAcrossDaylightSavingTime`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DailyActivityScheduleTests.cs#L8)

### DiscordActivityDigestFormatterTests

- [ ] P09-U12 [`DiscordFormat_GroupsPeopleTranslatesValuesAndEscapesMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivityDigestFormatterTests.cs#L11)
- [ ] P09-U13 [`DiscordFormat_SplitsLargeDigestWithinDiscordLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivityDigestFormatterTests.cs#L36)

### DiscordForumPublicationTests

- [ ] P09-U14 [`ActivityPages_CreatePostsAndUpdateStarterMessages`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordForumPublicationTests.cs#L52)

## P10 — Synthèse locale

Ce lot cible les modules `ollama`, `activity::summary`.

### OllamaActivityDigestSummarizerTests

- [ ] P10-I01 [`Summarizer_AggregatesOnlyUpdatedActivitiesInTheNineToNineWindow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L20)
- [ ] P10-I02 [`Summarizer_DigestMismatch_RefusesToCallChat`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L104)
- [ ] P10-I03 [`Summarizer_GroupsSeveralActivitiesWhenModelReturnsAnInvalidCell`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L140)
- [ ] P10-I04 [`Summarizer_KeepsProfilesWithNoActivityUpdatedInTheWindow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L88)
- [ ] P10-I05 [`Summarizer_SharesInputBudgetAcrossActivitiesOfEachProfile`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L172)
- [ ] P10-I06 [`Summarizer_UsesRecordedBlockerWhenModelOmitsIt`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L122)

### ActivityDigestCoordinatorTests

- [ ] P10-U07 [`Coordinator_PersistsGeneratedSummaryBeforeRetryingItsPublication`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L120)

### DiscordActivitySummaryFormatterTests

- [ ] P10-U08 [`DiscordSummaryFormat_CreatesOneTableLikeEmbedPerPerson`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivitySummaryFormatterTests.cs#L52)
- [ ] P10-U09 [`DiscordSummaryFormat_UsesFourFieldsPerPersonAndSanitizesMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivitySummaryFormatterTests.cs#L11)

### OllamaModelProvisionerTests

- [ ] P10-U10 [`PullAndVerifyAsync_DigestMismatch_Throws`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L32)
- [ ] P10-U11 [`PullAndVerifyAsync_InvalidExpectedDigest_RejectsBeforePull`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L65)
- [ ] P10-U12 [`PullAndVerifyAsync_MatchingModel_Completes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L13)
- [ ] P10-U13 [`PullAndVerifyAsync_ModelMissing_Throws`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L49)

## P11 — Rétention et maintenance

Ce lot cible les modules `storage::retention`, `jobs::retention`.

### RetentionMigrationTests

- [ ] P11-I01 [`Migration_ConvertsExistingRetentionTimestampWithoutChangingItsInstant`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionMigrationTests.cs#L11)

### RetentionTests

- [ ] P11-I02 [`Cleanup_DeletesLargeHistoriesInBatchesWithoutTrackingRows`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L292)
- [ ] P11-I03 [`Cleanup_UsesConfiguredPeriodsAndPreservesPendingWorkAndActiveAlerts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L15)
- [ ] P11-I04 [`LongerConfiguredPeriods_KeepHistoryPastDefaultCutoffs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L235)
- [ ] P11-I05 [`PullRequestBatch_RollsBackReminderDeletionWhenPullRequestDeletionFails`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L351)
- [ ] P11-I06 [`Questions_AreDeletedOnlyWhenConfiguredAndNoNoticeIsPending`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L168)
- [ ] P11-I07 [`RetentionQueries_UseTheTimestampIndexes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L390)

### RetentionWorkerTests

- [ ] P11-I08 [`ProcessAsync_ResolvesAScopedStoreAndPrunesAtCurrentTime`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Workers/RetentionWorkerTests.cs#L17)
