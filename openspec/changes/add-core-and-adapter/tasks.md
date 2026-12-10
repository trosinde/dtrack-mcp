# Tasks

## 1. Solution

- [x] 1.1 `DTrackMcp.sln`, `Directory.Build.props` (net10.0, nullable, warnings as errors), `Directory.Packages.props`, Core, Server (`dtrack-mcp`), tests; verify `dotnet build DTrackMcp.sln`
- [x] 1.2 `CLAUDE.md`, `.gitignore`, `README.md`, `docs/developer.md`; verify manual review

## 2. Connections and API keys

- [x] 2.1 Connection model, URL validation (HTTPS, HTTP only with `--allow-http`), single default, unique names; verify `ConnectionStoreTests.Plain_http_needs_explicit_confirmation`, `ConnectionStoreTests.Only_one_default_and_single_connection_is_implicit_default`
- [x] 2.2 DPAPI protector, environment fallback, key never in `connections.json`, key file removed with the connection, scrubber; verify `ConnectionStoreTests.Api_key_is_stored_encrypted_and_never_in_connections_json`, `ConnectionStoreTests.Environment_key_is_used_when_nothing_is_stored`, `ConnectionStoreTests.Missing_key_says_what_to_do`, `ConnectionStoreTests.Remove_deletes_the_key`, `ConnectionStoreTests.Scrubber_removes_api_keys_and_auth_headers`
- [x] 2.3 CLI `dtrack-mcp connection list|add|set-key|test|hide|unhide|write|remove`; verify `ConnectionCommandTests.Add_test_list_hide_write_remove`, `ConnectionCommandTests.Unknown_verb_prints_usage`
- [x] 2.4 Version detection, 4.x refused, frontend URL detected, capabilities; verify `DTrackClientContractTests.Detection_*`, `ConnectionCommandTests.Test_of_a_4x_server_is_refused`, `ExecutorTests.Unsupported_version_is_refused_with_the_reason`, `SimulatorEndToEndTests.Dependency_track_4_is_refused`
- [x] 2.5 Paging to the end (v1 and v2), size cap, `X-Api-Key` header, retry once on 429/503, deprecation warning; verify `DTrackClientContractTests.Paging_*`, `DTrackClientContractTests.Deprecation_*`, `DTrackClientContractTests.Rate_limit_is_retried_once`, `SimulatorEndToEndTests.Project_list_is_paged_to_the_end`, `SimulatorEndToEndTests.Deprecated_endpoint_warns_on_stderr_and_still_answers`
- [x] 2.6 Key rights (team and service-account keys) and expiry from the connection test; verify `DTrackClientContractTests.Team_key_falls_back_to_team_self`, `DTrackClientContractTests.Service_account_key_reads_its_own_permissions`, `SimulatorEndToEndTests.Cli_test_detects_version_rights_and_tree`, `SimulatorEndToEndTests.Expired_key_is_reported_without_the_key`, `ManagerTests.Traffic_light_follows_expiry_and_reminder_days`

## 3. Product hierarchy

- [x] 3.1 Tree from parent references, placeholders, paths, leaves under a node, cycles; verify `HierarchyTests.Tree_has_nodes_leaves_and_paths`, `HierarchyTests.Invisible_parents_become_placeholders_with_their_name`, `HierarchyTests.Cycles_do_not_hang`, `SimulatorEndToEndTests.Hierarchy_with_portfolio_access_control_shows_placeholders`
- [x] 3.2 Project references (UUID, path, "name version", name) and versions newest first; verify `HierarchyTests.Match_finds_by_path_label_name_or_uuid`, `HierarchyTests.Name_matches_the_node_and_versions_are_listed_newest_first`, `HierarchyTests.Versions_compare_numerically`
- [x] 3.3 Applied tree, rescan diff, permission paths from the applied tree; verify `HierarchyTests.Snapshot_round_trips_and_diff_finds_new_moved_removed`, `HierarchyTests.Permissions_follow_the_applied_tree_until_a_move_is_applied`

## 4. MCP adapter

- [x] 4.1 Stdio host with the MCP SDK, stderr-only diagnostics, client name from `initialize`, tool errors as results; verify `ServerProtocolTests.Initialize_and_list_tools`, `ServerProtocolTests.Call_tool_uses_client_name_from_initialize`, `ServerProtocolTests.Tool_errors_are_results_not_protocol_errors`
- [x] 4.2 Connection selection (default, case-insensitive, unknown → list); verify `ExecutorTests.Unknown_connection_lists_configured_ones`, `ExecutorTests.No_connection_configured_says_what_to_do`, `ExecutorTests.Missing_key_names_the_connection`, `ExecutorTests.Rejected_key_is_marked_and_never_echoed`
- [x] 4.3 Tool list with connection names in the schema, write tools hidden until switched on; verify `ExecutorTests.Tool_list_names_connections_and_hides_write_tools_by_default`, `ExecutorTests.Write_tools_are_listed_once_triage_write_is_set_somewhere`
- [ ] 4.4 `notifications/tools/list_changed` on file changes and on "reload" (`ToolListMonitor`); verify manual check: edit `permissions.json` while a client is connected and watch the tool list refresh – no automated test yet
- [x] 4.5 `dtrack_list_connections`, `ping`; verify `ExecutorTests.System_tools_work_without_dependency_track`

## 5. Permissions, approvals, log

- [x] 5.1 Modes and levels along the hierarchy; verify `PermissionTests.Defaults_read_allowed_write_blocked_and_system_always_allowed`, `PermissionTests.Deepest_level_wins_along_the_product_tree`, `PermissionTests.Per_tool_beats_per_group_on_the_same_level`, `PermissionTests.Project_keys_ignore_uuid_case`, `PermissionTests.Node_override_keeps_a_globally_blocked_group_usable_below_it`
- [x] 5.2 Key rights and hidden projects restrict; verify `PermissionTests.Missing_right_blocks_even_when_the_mode_allows`, `PermissionTests.Coarse_analysis_right_counts_for_writing`, `PermissionTests.Hidden_parent_refuses_every_tool_below_it`, `ToolTests.Find_affected_refuses_hidden_projects`
- [x] 5.3 Blocked tools left out of the list or named in the description; verify `PermissionTests.Tool_blocked_globally_is_not_listed_and_not_sent_to_dependency_track`, `PermissionTests.Tool_blocked_for_a_node_names_it_in_its_description`
- [x] 5.4 Ask → approval over the pipe, Manager missing → denied at once, pause; verify `PermissionTests.Ask_without_manager_is_denied_at_once`, `PermissionTests.Ask_approved_runs_and_the_request_names_the_path`, `PermissionTests.Ask_denied_says_so`, `PermissionTests.Paused_server_refuses_calls`, `ManagerTests.Server_registers_and_approval_round_trips`, `ManagerTests.Stop_and_resume_reach_the_servers`
- [x] 5.5 Audit log with metadata only; verify `ExecutorTests.Audit_record_has_metadata_only`
- [ ] 5.6 Audit retention of 30 days (`AuditLog.Cleanup` at server start); verify manual check: place an `audit-*.jsonl` older than 30 days in `logs\` and start the server – no automated test yet
- [x] 5.7 CSV export of the log; verify `ManagerTests.Export_writes_the_filtered_rows`
