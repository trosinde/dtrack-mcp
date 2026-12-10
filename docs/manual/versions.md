# Dependency-Track versions

The server supports **Dependency-Track 5.x** only. It reads the version at every connection test and at the
first call (`GET /api/version`) and adapts its requests. A 4.x instance is refused with “Dependency-Track
… is not supported – the server needs Dependency-Track 5.x or newer.”; its tools answer with the same
message.

| Version | What the server uses |
|---|---|
| 5.0 – 5.1 | Team API keys; product tree from API v1; components from API v2 |
| 5.2 | Also service-account API keys with their own permissions |
| 5.3 and newer | Projects from API v2 |

The server uses API v2 where the instance offers the function, v1 otherwise. When Dependency-Track reports
a call as deprecated, a warning goes to the log and the Manager shows it on the connection. What the
instance lacks is left out and named in the server instructions the AI receives.

## What changed in version 5

Five changes in Dependency-Track 5 shape how the server works:

- **Paging:** findings and affected projects come in pages of 100 by default. The server always reads to
  the end, otherwise products would be missing silently.
- **Affected projects:** the query per vulnerability returns only name, version, active and affected
  components; the server adds path and analysis.
- **Hierarchy:** children no longer come with the project list; the server builds the tree from the
  parent of each project.
- **No full-text search:** version 5 removed it; `dtrack_find_component` therefore matches name, group or
  purl exactly.
- **API v1 and v2:** both exist side by side; see above.

## API keys

The server takes the API key the area shares – a team key or, from 5.2, a service-account key. Team keys
have no expiry; for keys that expire, enter the date in the Manager to get a reminder.
