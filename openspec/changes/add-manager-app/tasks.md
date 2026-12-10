# Tasks

## 1. Shell

- [x] 1.1 Tray, status, navigation, autostart; verify `ManagerTests.Tray_status_navigation_and_autostart`
- [ ] 1.2 Single instance per user, second start shows the window; verify manual check on Windows (start the Manager twice) – no automated test
- [x] 1.3 Pipe host: registration, approvals, Stop/Resume; verify `ManagerTests.Server_registers_and_approval_round_trips`, `ManagerTests.Stop_and_resume_reach_the_servers`

## 2. Overview

- [x] 2.1 Figures from the log, connection rows, rights pill, Stop toggle, key hint; verify `ManagerTests.Figures_from_log_and_connection_rows`, `ManagerTests.Writes_count_changed_assessments_and_hidden_releases_are_not_counted`, `ManagerTests.Rights_pill_from_the_key_permissions`, `ManagerTests.Stop_toggles_and_key_hint`

## 3. Connections

- [x] 3.1 Key never shown, plain HTTP needs the tick, rights listed; verify `ManagerTests.Key_is_never_shown_only_replaced`, `ManagerTests.Plain_http_needs_the_tick`, `ManagerTests.Stored_rights_are_listed_per_permission`
- [x] 3.2 Test with version, rights, first tree applied, changed tree points to review; verify `ManagerTests.Test_shows_version_and_rights_and_applies_the_first_tree`, `ManagerTests.Test_with_a_changed_tree_points_to_review_and_keeps_the_applied_tree`, `ManagerTests.New_key_is_tested_without_saving`, `ManagerTests.Success_stores_version_and_rights_and_clears_auth_failure`, `ManagerTests.Rejected_key_is_recorded_and_never_echoed`, `ManagerTests.Version_before_5_is_refused_but_recorded`
- [x] 3.3 Audit comment toggle, URL change forgets detection, remove deletes key and tree, unsaved changes asked; verify `ManagerTests.Audit_comment_toggle_is_persisted`, `ManagerTests.Another_url_forgets_detection_rights_and_tree`, `ManagerTests.Remove_deletes_connection_key_and_tree`, `ManagerTests.Unsaved_changes_are_asked_before_leaving`
- [x] 3.4 Key status and reminders; verify `ManagerTests.Traffic_light_follows_expiry_and_reminder_days`, `ManagerTests.Auth_failure_and_missing_key_are_red`, `ManagerTests.Reminder_is_shown_once_a_day`

## 4. Setup wizard

- [x] 4.1 Steps Connection, Products, one per product, Summary; test before Next; nothing saved before Apply; verify `ManagerTests.Next_needs_a_passed_test`, `ManagerTests.Duplicate_name_and_missing_key_are_refused_before_testing`, `ManagerTests.Back_keeps_choices`
- [x] 4.2 Discovery table with rights per tool group, filter, status and placeholders; verify `ManagerTests.Products_step_shows_the_discovery_table`, `ManagerTests.Parent_the_key_cannot_see_is_a_placeholder_row_that_cannot_be_selected`
- [x] 4.3 Mode per tool group per product, locked without the right, Skip the rest, Apply saves connection, key, hidden products, changed modes and tree; verify `ManagerTests.Full_run_sets_up_selected_products_with_per_product_modes`, `ManagerTests.Key_without_a_right_locks_the_group_with_the_reason`, `ManagerTests.Skip_the_rest_keeps_defaults_that_follow_later_global_changes`
- [x] 4.4 "Discover products" for an existing connection; verify `ManagerTests.Existing_connection_starts_at_products_and_marks_configured`, `ManagerTests.Discover_products_on_connections_opens_the_wizard_for_that_connection`

## 5. Tools and permissions

- [x] 5.1 Matrix from the applied tree, cycle and inheritance, tool rows; verify `ManagerTests.Matrix_rows_follow_the_applied_product_tree`, `ManagerTests.Cycle_sets_a_mode_that_is_inherited_down_the_tree`, `ManagerTests.Defaults_and_connection_levels_pass_down`, `ManagerTests.Tool_rows_override_their_group`, `ManagerTests.Placeholder_rows_for_parents_the_key_cannot_see_pass_settings_down`
- [x] 5.2 Save permissions, hidden projects, max findings per job; effective column; unsaved asked; verify `ManagerTests.Save_writes_permissions_hidden_projects_and_max_findings`, `ManagerTests.Rights_pill_and_effective_follow_the_key`, `ManagerTests.Unsaved_permissions_are_asked_before_leaving`
- [x] 5.3 Rescan and Apply; verify `ManagerTests.Rescan_lists_changes_and_apply_uses_them`, `ManagerTests.First_rescan_applies_the_tree_at_once`, `ManagerTests.Rescan_shows_changes_and_apply_takes_them_over`, `ManagerTests.Remembered_scan_is_used_until_applied_and_forget_removes_both`, `ManagerTests.Apply_tree_stores_without_placeholders`, `ManagerTests.Show_tree_opens_tools_for_this_connection`

## 6. Approval window

- [x] 6.1 Read approval headline, details, countdown, why asked; verify `ManagerTests.Read_approval_headline_details_and_countdown`, `ManagerTests.Why_asked_names_the_level_that_asks`
- [x] 6.2 Write approval with source, assessment, targets and skipped ones; verify `ManagerTests.Copy_approval_shows_source_assessment_and_skipped_targets`, `ManagerTests.Single_change_and_preview_texts`

## 7. Activity log

- [x] 7.1 Filters, summary, pending collapse, write job details, export; verify `ManagerTests.Filters_summary_and_pending_collapse`, `ManagerTests.Write_jobs_filter_and_details_show_result_per_finding`, `ManagerTests.Single_finding_job_without_preview_or_approval`, `ManagerTests.Export_writes_the_filtered_rows`

## 8. Clients

- [x] 8.1 Claude Desktop and VS Code configs written with backup, broken config untouched, JSONC kept valid, WSL path; verify `ManagerTests.Write_keeps_other_entries_and_backs_up`, `ManagerTests.Claude_desktop_from_scratch`, `ManagerTests.Broken_config_is_reported_and_not_changed`, `ManagerTests.Remove_from_jsonc_keeps_the_rest_valid`, `ManagerTests.Wsl_path`
- [x] 8.2 No secret in snippets and prompts, handshake names, "Try it"; verify `ManagerTests.Snippets_and_prompts_hold_no_secret`, `ManagerTests.Handshake_names_match_their_client`, `ManagerTests.Try_it_asks_about_cves_on_the_default_connection`, `ManagerTests.Clients_page_try_it_names_connection_and_first_product`

## 9. Updates

- [x] 9.1 Velopack updates after confirmation, servers asked to exit first, portable never updates; verify `UpdaterStatusTests.Portable_never_offers_updates`, `UpdaterStatusTests.Apply_only_after_check_and_asks_servers_to_exit_first`, `UpdaterStatusTests.Servers_still_running_abort_the_update`, `UpdaterStatusTests.Footer_follows_update_service_and_update_needs_confirmation`, `UpdaterStatusTests.Exit_request_reaches_servers_and_host_waits`, `UpdaterStatusTests.Updates_come_from_github_releases_unless_update_json_says_otherwise`

## 10. WPF views

- [ ] 10.1 XAML pages, themes and windows match `docs/design/`; verify manual check on Windows and `tools/Screenshots` (screenshots workflow) – no automated UI test
