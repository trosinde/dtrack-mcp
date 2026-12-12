# Tasks

## 1. Writer and guard

- [x] 1.1 `DTrackWriter` with `PUT /api/v1/analysis` only, no repeat; verify `DTrackClientContractTests.Writer_puts_the_analysis_with_isSuppressed`, `DTrackClientContractTests.Writer_put_is_not_repeated_after_a_server_error`
- [x] 1.2 Write guard over `src/`; verify `WriteGuardTests.Only_DTrackWriter_sends_writing_requests`, `WriteGuardTests.DTrackWriter_exists_once_in_Core_and_puts_only_the_analysis`, `WriteGuardTests.Guard_finds_a_planted_put_and_forbidden_endpoints`

## 2. dtrack_set_analysis

- [x] 2.1 Blocked by default, missing right blocks; verify `TriageWriteTests.Blocked_by_default`, `TriageWriteTests.Missing_write_right_blocks`, `SimulatorWriteTests.Write_tools_are_blocked_by_default`, `SimulatorWriteTests.Key_without_analysis_right_gets_no_write_tools`
- [x] 2.2 Single finding written with attribution comment, `AuditComment` switch; verify `TriageWriteTests.Single_finding_writes_with_attribution_comment`, `TriageWriteTests.Audit_comment_can_be_switched_off`
- [x] 2.3 Rules (justification only with NOT_AFFECTED, details for NOT_AFFECTED and FALSE_POSITIVE); verify `TriageWriteTests.Rules_refuse_inconsistent_assessments`, `SimulatorWriteTests.Set_analysis_checks_rules_and_blocked_projects`
- [x] 2.4 Dry run, `previewId` executed once; verify `TriageWriteTests.Dry_run_then_preview_id_executes_once`, `SimulatorWriteTests.Set_analysis_dry_run_then_execute_preview`
- [x] 2.5 Stamp and "changed since read"; verify `TriageWriteTests.Changed_since_read_is_skipped`, `SimulatorWriteTests.Finding_changed_between_dry_run_and_execute_is_skipped`, `SimulatorWriteTests.Stale_stamp_is_skipped_in_the_dry_run`, `SimulatorWriteTests.Stale_stamp_without_dry_run_reports_the_skip`

## 3. dtrack_copy_analysis

- [x] 3.1 Copy to a node, skip "already assessed", report each target; verify `TriageWriteTests.Copy_to_a_node_writes_open_targets_and_skips_assessed`, `SimulatorWriteTests.Copy_analysis_to_a_node_reports_each_target`
- [x] 3.2 `overwrite`; verify `TriageWriteTests.Copy_with_overwrite_replaces_assessed_targets`

## 4. Approval, limits, records

- [x] 4.1 Ask sends a write approval with targets and skipped ones; Deny writes nothing; no Manager refuses; verify `TriageWriteTests.Ask_sends_an_approval_with_targets_and_skipped_ones`, `TriageWriteTests.Ask_denied_writes_nothing`, `SimulatorWriteTests.Ask_without_manager_is_refused`
- [x] 4.2 Limit per job (`MaxWriteFindings`); verify `TriageWriteTests.Job_limit_is_enforced`
- [x] 4.3 Previews expire and are taken once, IDs "p-" plus 8 hex; verify `WriteStoreTests.Preview_expires_and_is_taken_once`, `WriteStoreTests.Ids_look_like_p_and_eight_hex`
- [x] 4.4 Job files without comment or details text, kept 30 days; verify `WriteStoreTests.Job_file_holds_no_comment_or_details_text`, `WriteStoreTests.Jobs_round_trip_and_expire_after_30_days`
