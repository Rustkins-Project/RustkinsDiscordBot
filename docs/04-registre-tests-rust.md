# Registre de parité des tests .NET vers Rust

[Plan de réécriture](04-plan-reecriture-rust.md) · [Version .NET de référence](https://github.com/Rustkins-Project/RustkinsDiscordBot/tree/fd27369299dc10834a7f47fe7180f7c61982842f)

Le 15 décembre 2026, les rapports TRX de la compilation Release comptent **144 cas réussis**, dont 82 unitaires (U) et 62 d’intégration (I). Aucun échec ni cas ignoré. Les liens ouvrent les méthodes d’origine au commit de référence, y compris les deux variantes de chacun des deux tests paramétrés.

## Lecture du registre

Chaque ligne relie le scénario .NET à un test Rust exécuté localement. Un même test peut vérifier plusieurs scénarios au cours d’une séquence. Le [contrôle de parité](../scripts/verify-parity.py) vérifie que chaque nom existe dans le fichier indiqué et figure dans le rapport des tests réussis.

Les deux migrations historiques de dates EF Core sont remplacées par une vérification des instants UTC et des échéances après migration ou restauration SQLx sur le nouveau schéma. Les tests de l’adaptateur Discord utilisent Serenity et des réponses HTTP simulées. La recette sur un serveur Discord réel reste distincte.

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

### HealthEndpointTests

- [x] P01-I01 [`Readiness_MigrationNotApplied_ReturnsUnavailableThenReady`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/HealthEndpointTests.cs#L11) → [`p01_i01_readiness_and_legacy_guard`](../src/http/tests.rs)

### OpenApiTests

- [x] P01-I02 [`OpenApi_DevelopmentDocument_DescribesInternalStatus`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/OpenApiTests.cs#L9) → [`p01_i02_development_contract`](../src/http/tests.rs)

### BusinessStateTests

- [x] P01-U03 [`ActivityJson_PreservesExistingStringValues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L43) → [`p01_u03_activity_json_roundtrips_all_producer_types_and_statuses`](../src/activity/tests.rs)
- [x] P01-U04 [`PersistedValues_RoundTripThroughExplicitConversions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L11) → [`p01_u04_workflow_values`](../src/github/tests/ci.rs)
- [x] P01-U05 [`UnknownValues_AreRejectedAtBoundaries`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Domain/BusinessStateTests.cs#L33) → [`p01_u05_rejects_unknown_activity_values_in_markdown_and_json`](../src/activity/tests.rs)

### ContainerHealthCheckTests

- [x] P01-U06 [`ReadyEndpointFailure_ReturnsOne`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Http/ContainerHealthCheckTests.cs#L18) → [`p01_u06_failed_probe`](../src/main.rs)
- [x] P01-U07 [`ReadyEndpointSuccess_ReturnsZero`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Http/ContainerHealthCheckTests.cs#L9) → [`p01_u07_successful_probe`](../src/main.rs)

### TeamDirectoryTests

- [x] P01-U08 [`TeamDirectory_ConfiguredMember_MapsLoginAndAllowsValidation`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Team/TeamDirectoryTests.cs#L20) → [`p01_u08_team_identity_and_aliases`](../src/config/tests.rs)
- [x] P01-U09 [`TeamDirectory_DuplicateLogin_RejectsConfiguration`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Team/TeamDirectoryTests.cs#L8) → [`p01_u09_rejects_bad_configurations`](../src/config/tests.rs)

## P02 — SQLite, files et administration

### DurableQueueOperationsTests

- [x] P02-I01 [`DeterministicFailureMovesDirectlyToDeadLetter`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L201) → [`p02_i01_permanent_error_is_immediate`](../src/queue/tests.rs)
- [x] P02-I02 [`FifthFailureSignalsTheDeadLetterTransition`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L174) → [`p02_i02_fifth_failure_ends_retry`](../src/queue/tests.rs)
- [x] P02-I03 [`StatusesExposeFailedBacklogsAndRequeueIsIdempotentForEveryQueue`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L13) → [`p02_i03_every_queue_has_independent_replay`](../src/queue/tests.rs)
- [x] P02-I04 [`SuccessfulCompletionUpdatesTheQueueCheckpoint`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L144) → [`p02_i04_checkpoint_survives_history_purge`](../src/queue/tests.rs)
- [x] P02-I05 [`TransientFailureHonorsRetryNotBefore`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueOperationsTests.cs#L235) → [`p02_i05_respects_provider_deadline`](../src/queue/tests.rs)

### DurableQueueQueryTests

- [x] P02-I06 [`Migration_PreservesExistingTextDeadlinesAsEpochValues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L100) → [`p02_i06_millisecond_deadlines_survive_restart_and_migration`](../src/queue/tests.rs)
- [x] P02-I07 [`PullRequestQueue_FiltersOrdersAndLimitsDueRows`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L13) → [`p02_i07_due_ordered_and_bounded`](../src/queue/tests.rs)
- [x] P02-I08 [`QueuePlans_UseCompositeStateAndDeadlineIndexes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/DurableQueues/DurableQueueQueryTests.cs#L40) → [`p02_i08_composite_index`](../src/queue/tests.rs)

### InternalStatusEndpointTests

- [x] P02-I09 [`InternalStatus_AiClientCredentials_ReturnForbiddenProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L67) → [`p02_i09_client_cannot_access_status`](../src/http/tests.rs)
- [x] P02-I10 [`InternalStatus_InvalidCredentials_ReturnsUnauthorizedProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L20) → [`p02_i10_wrong_token_challenge`](../src/http/tests.rs)
- [x] P02-I11 [`InternalStatus_RequeueFailedQueue_IsAuthenticatedAndIdempotent`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L104) → [`p02_i11_authenticated_idempotent_requeue`](../src/http/tests.rs)
- [x] P02-I12 [`InternalStatus_RequeueWithAiClientCredentials_ReturnsForbiddenProblem`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L84) → [`p02_i12_client_cannot_requeue`](../src/http/tests.rs)
- [x] P02-I13 [`InternalStatus_ValidCredentials_ReturnsConfiguredTeamCount`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/InternalStatusEndpointTests.cs#L39) → [`p02_i13_status_contract`](../src/http/tests.rs)

### ProviderFailureClassifierTests

- [x] P02-U14 [`DiscordForbidden_IsDeterministic`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L11) → [`p02_u14_forbidden_is_permanent`](../src/queue/tests.rs)
- [x] P02-U15 [`GitHubRateLimit_IsTransientAndPreservesRetryAfter`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L27) → [`p02_u15_provider_retry_date_preserved`](../src/queue/tests.rs)
- [x] P02-U16 [`GitHubRateLimitedForbidden_IsTransient`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L41) → [`p02_u16_quota_forbidden_is_retryable`](../src/queue/tests.rs)
- [x] P02-U17 [`NetworkFailure_IsTransientWithStableCode`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Reliability/ProviderFailureClassifierTests.cs#L60) → [`p02_u17_network_failure`](../src/queue/tests.rs)

## P03 — Forums et interactions

### DiscordMessageReconcilerTests

- [x] P03-U01 [`Cancellation_StopsEnumeration`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L128) → [`p03_u01_cancellation_stops_scan`](../src/discord/tests.rs)
- [x] P03-U02 [`DiscordBoundary_UsesBoundedPageSizeAndCachesBotIdentity`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L40) → [`p03_u02_bounded_page_and_cached_bot`](../src/discord/tests.rs)
- [x] P03-U03 [`ForumPost_IsMatchedByNameAndBotOwnedStarterMessage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L10) → [`p03_u03_confirm_bot_owned_post_even_in_public_archives`](../src/discord/tests.rs)
- [x] P03-U04 [`MarkerAfterMoreThanOnePage_IsFoundWithinBound`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L60) → [`p03_u04_marker_on_second_page`](../src/discord/tests.rs)
- [x] P03-U05 [`MarkerBeyondMaximumPages_IsNotRead`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L78) → [`p03_u05_max_five_pages`](../src/discord/tests.rs)
- [x] P03-U06 [`MessagesOlderThanOperationWindow_AreNotReadFurther`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordMessageReconcilerTests.cs#L105) → [`p03_u06_ignore_older_than_grace`](../src/discord/tests.rs)

### DiscordReferenceRepairTests

- [x] P03-U07 [`DeletedMessage_RecreatesAndReturnsNewReference`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L10) → [`p03_u07_deleted_message_replaced`](../src/discord/tests.rs)
- [x] P03-U08 [`DeletedOrChangedChannel_RecreatesInConfiguredChannel`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L28) → [`p03_u08_deleted_or_changed_channel`](../src/discord/tests.rs)
- [x] P03-U09 [`TemporaryPermissionLoss_DoesNotInvalidateReference`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordReferenceRepairTests.cs#L46) → [`p03_u09_only_precise_404s_allow_repair`](../src/discord/tests.rs)

### DiscordTextTests

- [x] P03-U10 [`Sanitize_EscapesUntrustedMarkdownMentionsAndSpoilers`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L9) → [`p03_u10_sanitize`](../src/discord/text.rs)
- [x] P03-U11 [`Sanitize_TruncatesAtGraphemeBoundaryWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L23) → [`p03_u11_ellipsis`](../src/discord/text.rs)
- [x] P03-U12 [`Truncate_DoesNotSplitEmojiOrCombiningSequence`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordTextTests.cs#L33) → [`p03_u12_full_graphemes`](../src/discord/text.rs)

### ForumPostNameTests

- [x] P03-U13 [`LongTitle_KeepsMarkerAndValidUnicodeWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/ForumPostNameTests.cs#L8) → [`p03_u13_post_names`](../src/discord/text.rs)

### NetCordDiscordRestClientTests

- [x] P03-U14 [`ModifyMessage_UnarchivesThreadOnlyWhenNeeded(archived: False)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/NetCordDiscordRestClientTests.cs#L13) → [`p03_u14_no_reopening_when_active`](../src/discord/tests.rs)
- [x] P03-U15 [`ModifyMessage_UnarchivesThreadOnlyWhenNeeded(archived: True)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/NetCordDiscordRestClientTests.cs#L13) → [`p03_u15_reopen_before_editing_archived`](../src/discord/tests.rs)

### QuestionCommandRegistrarTests

- [x] P03-U16 [`GatewayDisabled_DoesNotCallDiscord`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/QuestionCommandRegistrarTests.cs#L10) → [`p03_u16_disabled_gateway`](../src/discord/gateway.rs)

## P04 — Questions et réponses

### QuestionEndpointTests

- [x] P04-I01 [`Questions_DirectAiClient_IsIdempotentAndReturnsValidatedAnswer`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/QuestionEndpointTests.cs#L20) → [`p04_i01_client_contract_owner_and_idempotency`](../src/questions/tests.rs)
- [x] P04-I02 [`Questions_RateLimit_ReturnsExplicit429`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/QuestionEndpointTests.cs#L169) → [`p04_i02_retries_use_the_rate_limit`](../src/questions/tests.rs)

### QuestionWorkflowTests

- [x] P04-I03 [`PendingPublicationAndAnswerNotice_ResumeAcrossContexts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Questions/QuestionWorkflowTests.cs#L56) → [`p04_i03_restart_and_races_on_disk`](../src/questions/tests.rs)
- [x] P04-I04 [`Workflow_UsesInjectedTimeForCreatedAndValidatedInstants`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Questions/QuestionWorkflowTests.cs#L15) → [`p04_i04_injected_clock`](../src/questions/tests.rs)

### AnswerInteractionHandlerTests

- [x] P04-U05 [`KnownCommand_ValidatesTheSelectedAnswer`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L18) → [`p04_u05_known_message_validates_once`](../src/questions/tests.rs)
- [x] P04-U06 [`UnauthorizedValidator_GetsARefusalAndIsAudited`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L48) → [`p04_u06_unauthorized_validation_is_audited`](../src/questions/tests.rs)
- [x] P04-U07 [`UnrelatedCommand_IsIgnoredWithoutAcknowledgement`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L73) → [`p04_u07_only_the_named_message_command`](../src/discord/gateway.rs)
- [x] P04-U08 [`WorkflowFailure_IsConvertedToAnEphemeralError`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L61) → [`p04_u08_storage_error_is_ephemeral`](../src/discord/gateway.rs)
- [x] P04-U09 [`WrongGuildOrChannel_IsRejectedBeforeResolvingTheWorkflow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Questions/AnswerInteractionHandlerTests.cs#L34) → [`p04_u09_wrong_guild_or_channel_avoids_db`](../src/discord/gateway.rs)

### DiscordQuestionMessagesTests

- [x] P04-U10 [`AnswerInOldChannel_IsRecreatedInConfiguredForum`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L154) → [`p04_u10_repair_after_forum_change`](../src/questions/tests.rs)
- [x] P04-U11 [`DeletedAnsweredMessage_IsRepublishedWithAnswerNotice`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L129) → [`p04_u11_repair_deleted_answer_post`](../src/questions/tests.rs)
- [x] P04-U12 [`ExistingPost_IsRecoveredAfterCreateResponseWasLost`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L68) → [`p04_u12_recover_lost_create_ack`](../src/questions/tests.rs)
- [x] P04-U13 [`ForbiddenAnsweredMessage_IsNotRepublished`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L176) → [`p04_u13_forbidden_does_not_republish_answer`](../src/questions/tests.rs)
- [x] P04-U14 [`LongQuestion_IsPublishedLosslesslyInBoundedThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L17) → [`p04_u14_question_parts_are_lossless`](../src/questions/messages.rs)
- [x] P04-U15 [`Publish_CreatesForumPostAndUsesItsThread`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L50) → [`p04_u15_short_post_in_question_forum`](../src/questions/tests.rs)
- [x] P04-U16 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L204) → [`p04_u16_rate_limit_and_cancellation`](../src/questions/tests.rs)
- [x] P04-U17 [`RetryAfterExternalSuccess_DoesNotDuplicateQuestionOrThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L92) → [`p04_u17_existing_parts_are_not_sent_twice`](../src/questions/tests.rs)
- [x] P04-U18 [`ShortQuestion_DoesNotAddThreadParts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordQuestionMessagesTests.cs#L42) → [`p04_u18_short_question`](../src/questions/messages.rs)

### QuestionWorkerTests

- [x] P04-U19 [`ProcessAsync_PublishesQuestionsAndAnswerNotices`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/QuestionWorkerTests.cs#L16) → [`p04_u19_worker_both_queues`](../src/questions/tests.rs)
- [x] P04-U20 [`ProcessAsync_RecordsEachProviderFailureAndContinues`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/QuestionWorkerTests.cs#L41) → [`p04_u20_worker_keeps_processing_after_failures`](../src/questions/tests.rs)

## P05 — GitHub App et webhooks

### GitHubApiClientRateLimitTests

- [x] P05-I01 [`ForbiddenPermissionError_DoesNotBecomeRateLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubApiClientRateLimitTests.cs#L27) → [`p05_i01_permissions_are_permanent_p05_i02_quotas_keep_deadline`](../src/github/tests/webhooks.rs)
- [x] P05-I02 [`ForbiddenPrimaryRateLimit_PreservesResetDeadline`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubApiClientRateLimitTests.cs#L13) → [`p05_i01_permissions_are_permanent_p05_i02_quotas_keep_deadline`](../src/github/tests/webhooks.rs)

### GitHubInstallationTokenProviderTests

- [x] P05-I03 [`MultipleClientsShareOneRefreshAndDoNotRereadPemWhileTokenIsValid`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubInstallationTokenProviderTests.cs#L12) → [`p05_i03_concurrent_clients_refresh_once_and_cache_without_pem`](../src/github/tests/webhooks.rs)

### GitHubWebhookTests

- [x] P05-I04 [`GitHubWebhook_RequiresSignatureAndDeduplicatesDelivery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/GitHubWebhookTests.cs#L14) → [`p05_i04_signed_delivery_p06_i03_multi_pr_dedup_survives_reopen`](../src/github/tests/webhooks.rs)
- [x] P05-I05 [`GitHubWebhook_WorkflowRun_QueuesOnlyCompletedAllowedDelivery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Http/GitHubWebhookTests.cs#L67) → [`p05_i05_only_completed_allowed_workflows_are_queued`](../src/github/tests/webhooks.rs)

## P06 — Suivi des PR et rappels

### GitHubPullRequestSourceTests

- [x] P06-I01 [`GetAsync_AggregatesChecksAcrossAllPages`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubPullRequestSourceTests.cs#L15) → [`p06_i01_checks_paginate_and_votes_use_last_decisive_review`](../src/github/tests/prs.rs)
- [x] P06-I02 [`GetAsync_RejectsReviewHistoryBeyondSupportedLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubPullRequestSourceTests.cs#L33) → [`p06_i02_history_limit_checks_the_2001st_item`](../src/github/tests/prs.rs)

### PullRequestWorkflowTests

- [x] P06-I03 [`Delivery_DuplicateIsIgnoredAndPendingSurvivesNewContext`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L17) → [`p05_i04_signed_delivery_p06_i03_multi_pr_dedup_survives_reopen`](../src/github/tests/webhooks.rs)
- [x] P06-I04 [`Reminder_OnlyOpenRequestedReviewAndRetriesDurably`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L73) → [`p06_i04_recheck_at_send_and_retry_p06_u17_worker_completes_both_queues`](../src/github/tests/prs.rs)
- [x] P06-I05 [`Reminder_TeamReviewRequestIsActionable`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L116) → [`p06_i05_team_review_p06_i06_sync_preserves_counters_and_first_closure`](../src/github/tests/prs.rs)
- [x] P06-I06 [`Synchronize_UpdatesSameMessageAndPreservesReminderCounters`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/PullRequests/PullRequestWorkflowTests.cs#L38) → [`p06_i05_team_review_p06_i06_sync_preserves_counters_and_first_closure`](../src/github/tests/prs.rs)

### DiscordPullRequestMessagesTests

- [x] P06-U07 [`DeletedReference_UsesExistingReconciledMessage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L78) → [`p06_u07_deleted_reference_reconciles_then_edits`](../src/github/tests/prs.rs)
- [x] P06-U08 [`ExistingReference_ModifiesMessageWithoutScanningHistory`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L34) → [`p06_u08_edits_archived_reference_without_history`](../src/github/tests/prs.rs)
- [x] P06-U09 [`ExistingReminderMarker_PreventsDuplicateSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L162) → [`p06_u09_existing_reminder_marker_prevents_duplicate`](../src/github/tests/prs.rs)
- [x] P06-U10 [`ForbiddenReference_IsNotTreatedAsDeleted`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L110) → [`p06_u10_forbidden_p06_u12_limited_and_cancelled_never_recreate`](../src/github/tests/prs.rs)
- [x] P06-U11 [`NewPullRequest_CreatesForumPostWithOnlyRequestedMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L19) → [`p06_u11_targeted_mentions_p06_u13_old_forum_p06_u14_escape_p06_u15_embedded_marker`](../src/github/tests/prs.rs)
- [x] P06-U12 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L138) → [`p06_u10_forbidden_p06_u12_limited_and_cancelled_never_recreate`](../src/github/tests/prs.rs)
- [x] P06-U13 [`ReferenceInOldChannel_IsRecreatedInConfiguredForum`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordPullRequestMessagesTests.cs#L58) → [`p06_u11_targeted_mentions_p06_u13_old_forum_p06_u14_escape_p06_u15_embedded_marker`](../src/github/tests/prs.rs)

### PullRequestMessageTests

- [x] P06-U14 [`MessageContent_EscapesUntrustedGitHubMarkdown`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/PullRequests/PullRequestMessageTests.cs#L40) → [`p06_u11_targeted_mentions_p06_u13_old_forum_p06_u14_escape_p06_u15_embedded_marker`](../src/github/tests/prs.rs)
- [x] P06-U15 [`MessageMarker_IgnoresMarkerEmbeddedInAnotherPullRequest`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/PullRequests/PullRequestMessageTests.cs#L13) → [`p06_u11_targeted_mentions_p06_u13_old_forum_p06_u14_escape_p06_u15_embedded_marker`](../src/github/tests/prs.rs)

### PullRequestWorkerTests

- [x] P06-U16 [`ProcessAsync_ClassifiesFailuresAndContinuesTheCycle`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/PullRequestWorkerTests.cs#L42) → [`p06_u16_classify_failure_and_continue`](../src/github/tests/prs.rs)
- [x] P06-U17 [`ProcessAsync_CompletesDeliveriesAndReminderOutbox`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/PullRequestWorkerTests.cs#L20) → [`p06_i04_recheck_at_send_and_retry_p06_u17_worker_completes_both_queues`](../src/github/tests/prs.rs)

## P07 — Alertes CI

### GitHubWorkflowJobsTests

- [x] P07-I01 [`FailedJobs_UsesExactAttemptAndAllPagesWithoutLogs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubWorkflowJobsTests.cs#L16) → [`p07_i01_attempt_jobs_paginate_p07_u09_delivery_and_notice_complete`](../src/github/tests/ci.rs)

### WorkflowNotificationTests

- [x] P07-I02 [`DiscordMarker_ReconcilesUnconfirmedFailureAndRecoveryBeforeOppositeTransition`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L99) → [`p07_i02_reconcile_failure_and_recovery_before_opposite_transition`](../src/github/tests/ci.rs)
- [x] P07-I03 [`FirstFailureAndRecovery_AreDurableAndIgnoreDuplicateOrOlderRuns`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L15) → [`p07_i03_first_failure_and_recovery_p07_i04_skip_obsolete_job_lookups`](../src/github/tests/ci.rs)
- [x] P07-I04 [`ObsoleteFailure_SkipsGitHubJobLookup`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L64) → [`p07_i03_first_failure_and_recovery_p07_i04_skip_obsolete_job_lookups`](../src/github/tests/ci.rs)
- [x] P07-I05 [`QueuedNewerSuccess_HoldsUnsentFailureUntilTransitionIsApplied`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L83) → [`p07_i05_newer_pending_success_holds_notice_p07_i06_unsent_and_cancelled_do_not_recover`](../src/github/tests/ci.rs)
- [x] P07-I06 [`UnsentFailureAndCancelledRun_DoNotCreateFalseRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/ContinuousIntegration/WorkflowNotificationTests.cs#L44) → [`p07_i05_newer_pending_success_holds_notice_p07_i06_unsent_and_cancelled_do_not_recover`](../src/github/tests/ci.rs)

### DiscordForumPublicationTests

- [x] P07-U07 [`WorkflowNotification_CreatesForumPostOnlyOnce`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordForumPublicationTests.cs#L15) → [`p07_u07_serenity_one_post_p07_u08_jobs_truncated_keep_link_and_marker`](../src/github/tests/ci.rs)

### DiscordWorkflowMessageFormatterTests

- [x] P07-U08 [`DiscordMessage_ContainsJobNamesAndLinkWithinLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/ContinuousIntegration/DiscordWorkflowMessageFormatterTests.cs#L10) → [`p07_u07_serenity_one_post_p07_u08_jobs_truncated_keep_link_and_marker`](../src/github/tests/ci.rs)

### WorkflowWorkerTests

- [x] P07-U09 [`ProcessAsync_AppliesDeliveriesAndSendsNotifications`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/WorkflowWorkerTests.cs#L14) → [`p07_i01_attempt_jobs_paginate_p07_u09_delivery_and_notice_complete`](../src/github/tests/ci.rs)
- [x] P07-U10 [`ProcessAsync_DeadLettersIndependentFailuresAndFinishesTheCycle`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/WorkflowWorkerTests.cs#L34) → [`p07_u10_invalid_delivery_and_independent_forbidden_notice_do_not_stop_the_cycle`](../src/github/tests/ci.rs)

## P08 — Runners et jobs

### GitHubMonitoringSourceTests

- [x] P08-I01 [`Source_ReadsOnlyConfiguredRunnerAndQueuedJobsWithoutLogs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubMonitoringSourceTests.cs#L14) → [`p08_i01_only_configured_runners_and_queued_jobs_p08_u15_all_targets`](../src/github/tests/infra.rs)

### MonitoringTests

- [x] P08-I02 [`DiscordMarker_ReconcilesLostAcknowledgementBeforeRunnerRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L160) → [`p08_i02_lost_runner_ack_p08_i07_threshold_and_single_recovery`](../src/github/tests/infra.rs)
- [x] P08-I03 [`DiscordMarker_ReconcilesQueuedJobBeforeResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L187) → [`p08_i03_lost_job_ack_p08_i04_observation_based_threshold_and_optional_resolution`](../src/github/tests/infra.rs)
- [x] P08-I04 [`QueuedJob_AlertsOncePerEpisodeAndCanReportResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L82) → [`p08_i03_lost_job_ack_p08_i04_observation_based_threshold_and_optional_resolution`](../src/github/tests/infra.rs)
- [x] P08-I05 [`QueuedJob_RequeueCancelsUnsentResolution`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L134) → [`p08_i05_requeued_job_cancels_resolution_p08_i08_relapse_cancels_runner_recovery`](../src/github/tests/infra.rs)
- [x] P08-I06 [`QueuedJob_UnpublishedAlertIsCancelledWhenJobDisappears`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L111) → [`p08_i06_job_disappears_p08_i09_runner_recovers_before_alert`](../src/github/tests/infra.rs)
- [x] P08-I07 [`Runner_AlertsAfterTwoOfflineChecksAndOnceOnRecovery`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L16) → [`p08_i02_lost_runner_ack_p08_i07_threshold_and_single_recovery`](../src/github/tests/infra.rs)
- [x] P08-I08 [`Runner_NewOfflineEpisode_CancelsUnsentRecoveryRetry`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L53) → [`p08_i05_requeued_job_cancels_resolution_p08_i08_relapse_cancels_runner_recovery`](../src/github/tests/infra.rs)
- [x] P08-I09 [`Runner_RecoveryBeforeAlertPublication_CancelsOfflineAlert`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Monitoring/MonitoringTests.cs#L39) → [`p08_i06_job_disappears_p08_i09_runner_recovers_before_alert`](../src/github/tests/infra.rs)

### DiscordInfrastructureMessagesTests

- [x] P08-U10 [`ExistingMarker_PreventsDuplicateSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L17) → [`p08_u10_existing_marker_p08_u12_sanitized_message_with_no_pings`](../src/github/tests/infra.rs)
- [x] P08-U11 [`Forbidden_IsPropagatedWithoutRetryingSend`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L79) → [`p08_u11_forbidden_p08_u13_rate_limit_and_cancellation`](../src/github/tests/infra.rs)
- [x] P08-U12 [`MissingMarker_SendsSanitizedNotificationWithoutMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L40) → [`p08_u10_existing_marker_p08_u12_sanitized_message_with_no_pings`](../src/github/tests/infra.rs)
- [x] P08-U13 [`RateLimitAndCancellation_ArePropagated`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordInfrastructureMessagesTests.cs#L55) → [`p08_u11_forbidden_p08_u13_rate_limit_and_cancellation`](../src/github/tests/infra.rs)

### MonitoringWorkerTests

- [x] P08-U14 [`ProcessAsync_IsolatesSourcesAndClassifiesNotificationFailures`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/MonitoringWorkerTests.cs#L32) → [`p08_u14_independent_sources_and_delivery_failures`](../src/github/tests/infra.rs)
- [x] P08-U15 [`ProcessAsync_ObservesAllTargetsAndSendsPendingNotifications`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/MonitoringWorkerTests.cs#L16) → [`p08_i01_only_configured_runners_and_queued_jobs_p08_u15_all_targets`](../src/github/tests/infra.rs)

## P09 — Journal et point factuel

### GitHubProjectActivitySourceTests

- [x] P09-I01 [`GitHubSource_ReadsMarkdownActivityFrontmatterFromRepositoryTree`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/GitHub/GitHubProjectActivitySourceTests.cs#L14) → [`p09_i01_loads_only_markdown_from_tree_with_four_sections`](../src/activity/tests.rs)

### SqliteActivityDigestStoreTests

- [x] P09-I02 [`SqliteStore_PersistsRetryScheduleAndKeepsTransientSummaryFailuresPending`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Activities/SqliteActivityDigestStoreTests.cs#L54) → [`p09_i02_summary_retries_seven_times_without_republishing_facts`](../src/activity/tests.rs)
- [x] P09-I03 [`SqliteStore_PersistsTheExactSnapshotAndPublicationState`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Activities/SqliteActivityDigestStoreTests.cs#L14) → [`p09_i03_exact_frozen_snapshot_and_delivery_status`](../src/activity/tests.rs)

### ActivityDigestCoordinatorTests

- [x] P09-U04 [`Coordinator_KeepsActiveAndRecentlyFinishedActivities`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L12) → [`p09_u04_active_or_recent_sorted_with_all_profiles_preserved`](../src/activity/tests.rs)
- [x] P09-U05 [`Coordinator_RetriesThePersistedSnapshotAndSkipsPublishedDigest`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L75) → [`p09_u05_restart_after_first_page_preserves_the_original_cards`](../src/activity/tests.rs)
- [x] P09-U06 [`Coordinator_UsesTheSameNineToNineWindowForUpdatedActivities`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L40) → [`p09_u06_window_start_inclusive_end_exclusive`](../src/activity/tests.rs)

### ActivityDigestWorkerTests

- [x] P09-U07 [`ProcessAsync_PersistsTheClassifiedFailureForTheDueStage`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L66) → [`p09_u07_classifies_and_records_a_truncated_tree_as_permanent`](../src/activity/tests.rs)
- [x] P09-U08 [`ProcessAsync_PublishesHistoricalRequeuedWorkBeforeTodaysSchedule`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L92) → [`p09_u08_historical_requeue_runs_before_todays_schedule`](../src/activity/tests.rs)
- [x] P09-U09 [`ProcessAsync_PublishesTheConfiguredLocalWindow(recentHours: 24, startUtcHour: 8)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L17) → [`p09_u09_local_calendar_day`](../src/activity/tests.rs)
- [x] P09-U10 [`ProcessAsync_PublishesTheConfiguredLocalWindow(recentHours: 6, startUtcHour: 2)`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Workers/ActivityDigestWorkerTests.cs#L17) → [`p09_u10_configurable_elapsed_hours`](../src/activity/tests.rs)

### DailyActivityScheduleTests

- [x] P09-U11 [`Schedule_UsesConfiguredParisLocalTimeAcrossDaylightSavingTime`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DailyActivityScheduleTests.cs#L8) → [`p09_u11_paris_dst_and_ambiguous_or_missing_hour`](../src/activity/tests.rs)

### DiscordActivityDigestFormatterTests

- [x] P09-U12 [`DiscordFormat_GroupsPeopleTranslatesValuesAndEscapesMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivityDigestFormatterTests.cs#L11) → [`p09_u12_french_labels_profiles_and_safe_mentions`](../src/activity/tests.rs)
- [x] P09-U13 [`DiscordFormat_SplitsLargeDigestWithinDiscordLimit`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivityDigestFormatterTests.cs#L36) → [`p09_u13_splits_below_discord_limit_and_repeats_profile`](../src/activity/tests.rs)

### DiscordForumPublicationTests

- [x] P09-U14 [`ActivityPages_CreatePostsAndUpdateStarterMessages`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Discord/DiscordForumPublicationTests.cs#L52) → [`p09_u14_pages_update_starters_using_distinct_stable_markers`](../src/activity/tests.rs)

## P10 — Synthèse locale

### OllamaActivityDigestSummarizerTests

- [x] P10-I01 [`Summarizer_AggregatesOnlyUpdatedActivitiesInTheNineToNineWindow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L20) → [`p10_i01_per_profile_only_updated_cards_and_minimal_model_projection`](../src/activity/tests.rs)
- [x] P10-I02 [`Summarizer_DigestMismatch_RefusesToCallChat`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L104) → [`p10_i02_digest_mismatch_refuses_chat`](../src/activity/tests.rs)
- [x] P10-I03 [`Summarizer_GroupsSeveralActivitiesWhenModelReturnsAnInvalidCell`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L140) → [`p10_i03_invalid_cell_uses_top_themes_and_two_examples`](../src/activity/tests.rs)
- [x] P10-I04 [`Summarizer_KeepsProfilesWithNoActivityUpdatedInTheWindow`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L88) → [`p10_i04_keeps_profiles_without_updates_without_calling_model`](../src/activity/tests.rs)
- [x] P10-I05 [`Summarizer_SharesInputBudgetAcrossActivitiesOfEachProfile`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L172) → [`p10_i05_per_profile_budgets_keep_all_cards_or_report_explicit_failure`](../src/activity/tests.rs)
- [x] P10-I06 [`Summarizer_UsesRecordedBlockerWhenModelOmitsIt`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Adapters/Ollama/OllamaActivityDigestSummarizerTests.cs#L122) → [`p10_i06_omitted_blocker_is_restored_from_recorded_facts`](../src/activity/tests.rs)

### ActivityDigestCoordinatorTests

- [x] P10-U07 [`Coordinator_PersistsGeneratedSummaryBeforeRetryingItsPublication`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/ActivityDigestCoordinatorTests.cs#L120) → [`p10_u07_reenable_and_resume_generated_summary_after_lost_discord_response`](../src/activity/tests.rs)

### DiscordActivitySummaryFormatterTests

- [x] P10-U08 [`DiscordSummaryFormat_CreatesOneTableLikeEmbedPerPerson`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivitySummaryFormatterTests.cs#L52) → [`p10_u08_one_embed_per_person_in_order`](../src/activity/tests.rs)
- [x] P10-U09 [`DiscordSummaryFormat_UsesFourFieldsPerPersonAndSanitizesMentions`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/DiscordActivitySummaryFormatterTests.cs#L11) → [`p10_u09_safe_mentions_four_fields_and_empty_defaults`](../src/activity/tests.rs)

### OllamaModelProvisionerTests

- [x] P10-U10 [`PullAndVerifyAsync_DigestMismatch_Throws`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L32) → [`p10_u10_provision_rejects_mismatched_digest`](../src/activity/tests.rs)
- [x] P10-U11 [`PullAndVerifyAsync_InvalidExpectedDigest_RejectsBeforePull`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L65) → [`p10_u11_invalid_expected_digest_rejected_before_pull`](../src/activity/tests.rs)
- [x] P10-U12 [`PullAndVerifyAsync_MatchingModel_Completes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L13) → [`p10_u12_provision_pulls_then_verifies_sha256`](../src/activity/tests.rs)
- [x] P10-U13 [`PullAndVerifyAsync_ModelMissing_Throws`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.UnitTests/Activities/OllamaModelProvisionerTests.cs#L49) → [`p10_u13_provision_rejects_missing_model`](../src/activity/tests.rs)

## P11 — Rétention et maintenance

### RetentionMigrationTests

- [x] P11-I01 [`Migration_ConvertsExistingRetentionTimestampWithoutChangingItsInstant`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionMigrationTests.cs#L11) → [`p11_i01_restore_preserves_instants_and_integrity`](../src/retention/tests.rs)

### RetentionTests

- [x] P11-I02 [`Cleanup_DeletesLargeHistoriesInBatchesWithoutTrackingRows`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L292) → [`p11_i02_multiple_batches_and_strict_boundary`](../src/retention/tests.rs)
- [x] P11-I03 [`Cleanup_UsesConfiguredPeriodsAndPreservesPendingWorkAndActiveAlerts`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L15) → [`p11_i03_preserves_pending_work_and_active_episodes`](../src/retention/tests.rs)
- [x] P11-I04 [`LongerConfiguredPeriods_KeepHistoryPastDefaultCutoffs`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L235) → [`p11_i04_custom_retention`](../src/retention/tests.rs)
- [x] P11-I05 [`PullRequestBatch_RollsBackReminderDeletionWhenPullRequestDeletionFails`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L351) → [`p11_i05_partial_delete_rolls_back`](../src/retention/tests.rs)
- [x] P11-I06 [`Questions_AreDeletedOnlyWhenConfiguredAndNoNoticeIsPending`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L168) → [`p11_i06_questions_opt_in_recent_and_pending`](../src/retention/tests.rs)
- [x] P11-I07 [`RetentionQueries_UseTheTimestampIndexes`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Persistence/Retention/RetentionTests.cs#L390) → [`p11_i07_indexed_cutoffs`](../src/retention/tests.rs)

### RetentionWorkerTests

- [x] P11-I08 [`ProcessAsync_ResolvesAScopedStoreAndPrunesAtCurrentTime`](https://github.com/Rustkins-Project/RustkinsDiscordBot/blob/fd27369299dc10834a7f47fe7180f7c61982842f/tests/RustkinsDiscordBot.IntegrationTests/Workers/RetentionWorkerTests.cs#L17) → [`p11_i08_injected_clock_and_pr_state_roundtrip`](../src/retention/tests.rs)
