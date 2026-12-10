# Tasks

## 1. Shared

- [x] 1.1 Project references to leaves, node expansion, `MaxLeavesPerCall`, per-project permission filter with notes; verify `ToolTests.Unknown_project_suggests_similar_ones`, `ToolTests.Name_of_a_node_means_the_node`, `ToolTests.Find_affected_refuses_hidden_projects`
- [x] 1.2 Alias lookup (`VulnLookup`) and compact answers (summary line plus JSON without empty fields); verify `ToolTests.Find_affected_lists_leaves_and_follows_aliases`, `OutputTests.Answers_are_one_summary_line_and_compact_json_without_empty_fields`
- [x] 1.3 Read tools send GET requests only; verify `ToolTests.Read_tools_never_write`, `SimulatorEndToEndTests.All_read_tools_against_the_sample_portfolio_send_only_GET`

## 2. Search

- [x] 2.1 `dtrack_get_vulnerability`; verify `ToolTests.Get_vulnerability_returns_severity_and_aliases`
- [x] 2.2 `dtrack_find_affected` with `includeAliases` and `activeOnly`; verify `ToolTests.Find_affected_lists_leaves_and_follows_aliases`, `SimulatorEndToEndTests.Find_affected_searches_aliases`
- [x] 2.3 `dtrack_find_component` (exact name/group or purl); verify `ToolTests.Find_component_by_name`

## 3. Findings

- [x] 3.1 `dtrack_get_hierarchy`; verify `ToolTests.Hierarchy_shows_the_tree_with_paths`, `SimulatorEndToEndTests.Hierarchy_with_portfolio_access_control_shows_placeholders`
- [x] 3.2 `dtrack_get_project_versions`; verify `ToolTests.Project_versions_newest_first`
- [x] 3.3 `dtrack_get_findings` with filters, `fields` and paging; verify `ToolTests.Findings_of_a_leaf_and_of_a_node`, `ToolTests.Findings_filter_by_state`, `SimulatorEndToEndTests.Findings_page_through_capped_server_pages_and_tool_pages`
- [x] 3.4 `dtrack_diff_findings`; verify `ToolTests.Diff_between_releases`, `SimulatorEndToEndTests.Diff_findings_between_releases`

## 4. Policies

- [x] 4.1 `dtrack_get_policy_violations`; verify `ToolTests.Policy_violations_of_a_leaf`, `SimulatorEndToEndTests.Missing_view_policy_violation_right_is_reported`

## 5. Triage read

- [x] 5.1 `dtrack_get_analysis` with comment history and `stamp`; verify `ToolTests.Analysis_carries_a_stamp_and_comments`
- [x] 5.2 `dtrack_find_related_analyses`; verify `ToolTests.Related_analyses_over_all_versions`
- [x] 5.3 Against a real Dependency-Track; verify `RealServerTests.Read_tools_end_to_end` (runs only with `DTRACKMCP_REAL_URL` and `DTRACKMCP_REAL_KEY`)
