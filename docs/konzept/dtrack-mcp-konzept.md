# Dependency-Track MCP Server – Konzept

Stand 2026-12-09 · Thorsten Rosin. Quelle: Claude-Doc «Dependency-Track MCP Server – Concept»; UI-Entwürfe unter `docs/design/`.

## Ziel und Umfang

Der Server gibt einem LLM die Werkzeuge, um CVEs in Dependency-Track über alle Produkte hinweg zu recherchieren, auszulesen und zu bewerten. Phase 1 deckt alle drei Use Cases ab; die Tools bilden Bausteine, die Abläufe setzt das LLM selbst zusammen.

| Use Case | Beispielfrage an die KI |
|---|---|
| 1 Betroffene Produkte finden | «Welche Produkte und Releases enthalten CVE-2024-1234?» |
| 2 Schwachstellen pro Produkt oder Release | «Welche offenen kritischen Lücken hat Alpha 3.2, und was ist seit 3.1 neu?» |
| 3 CVEs bewerten | «Setze CVE-2024-1234 in Alpha 3.2 auf ‹not affected›, Code nicht erreichbar, und übernimm das für alle 3.x-Versionen.» |

Der einzige Schreibzugriff sind Bewertungen von Findings. Die Projektstruktur in Dependency-Track ist gegeben; der Server liest sie nur. Nicht enthalten: SBOM-Upload, Projekte anlegen, verschieben oder löschen, Policies und Benachrichtigungen verwalten, Schwachstellen-Datenbank pflegen.

## Übernommener Rahmen

Aufbau, Installation, Doku und Freigabe-Logik sind identisch mit dem AzDO-, SonarQube- und Polarion-MCP-Server; abweichend ist nur, was Dependency-Track fachlich anders macht.

- **Stack:** .NET, nur Windows, MCP-Server über stdio plus WPF-Manager mit Tray-Icon namens «DTrack MCP Manager».
- **Installation:** Velopack ohne Admin-Rechte, zusätzlich ein ZIP; Releases mit dem selbstsignierten Code-Signing-Zertifikat.
- **Entwicklung:** spec-driven mit OpenSpec, Umsetzung mit Claude Code.
- **Repo:** öffentlich auf GitHub als [trosinde/dtrack-mcp](https://github.com/trosinde/dtrack-mcp), Absicherung gegen Änderungen Dritter identisch mit dem AzDO-Repo: nur trosinde darf auf main, alles andere nur per Pull Request; Branch-Schutz, Settings, Secrets, GitHub Actions und Releases wie dort.
- **Doku:** nur Englisch (Oberfläche, Server-Meldungen, Handbuch im Release-Output), README aus Nutzersicht, Screenshots aus der echten App.
- **Begriffe:** Verbindung = eine Dependency-Track-Instanz, Projekt = ein Dependency-Track-Projekt. Die Projekte bilden in Dependency-Track eine Hierarchie; die SBOMs liegen in den Leaves (siehe Produkthierarchie).
- **Versionsprüfung beim Verbinden:** Der Server liest die Dependency-Track-Version und bietet nur Tools und Felder an, die sie unterstützt, wie beim SonarQube-Server; fehlt der Instanz etwas, lässt der Server es weg und nennt das in den Server-Instructions.

## Dependency-Track 5

Zielversion ist Dependency-Track 5.x (allgemein verfügbar seit 9. Juni 2026); 4.x wird nicht unterstützt. Fünf Änderungen in v5 bestimmen, wie der Server arbeiten muss:

- **Blättern:** Findings und betroffene Projekte kommen in v5 standardmässig nur zu je 100 Einträgen. Der Server blättert immer bis zum Ende, sonst fehlen Produkte stillschweigend.
- **Betroffene Projekte:** Die Abfrage pro Lücke liefert nur Name, Version, aktiv und betroffene Komponenten; Pfad und Bewertung holt der Server dazu.
- **Hierarchie:** Kinder kommen nicht mehr mit der Projektliste, der Server liest sie pro Knoten.
- **Keine Volltextsuche:** v5 hat die Suche entfernt; `dtrack_find_component` sucht deshalb exakt über Name, Gruppe oder purl.
- **API v1 und v2:** Der Server nutzt v2, wo es die Funktion dort gibt, sonst v1. Meldet die Instanz einen Aufruf als veraltet, landet eine Warnung im Protokoll und im Manager.

Anmeldung: Der Server nimmt den API-Key, den der Bereich gemeinsam nutzt, egal ob Team-Key oder Service-Account-Key (ab 5.2). Läuft der Key ab, zeigt der Manager das Ablaufdatum mit Ampel und warnt 7 Tage vorher; Team-Keys ohne Ablauf zeigen «no expiry».

## Produkthierarchie

Der Server liest beim Verbinden alle Projekte, die der API-Key sehen darf, baut daraus die Hierarchie aus Dependency-Track nach und zeigt sie im Manager als Baum; Freigaben lassen sich auf jeder Stufe setzen.

- **Struktur:** Knoten sind die Eltern-Projekte in Dependency-Track (z. B. Produktfamilie → Produkt → Release), Leaves sind die Projekte mit SBOM und Findings. Die Struktur wird übernommen, wie sie ist.
- **Sichtbarkeit:** Sieht der Key ein Leaf, aber nicht dessen Eltern-Knoten, erscheint der Knoten grau als Platzhalter, damit der Pfad stimmt; ein Platzhalter hat keine eigenen Rechte, nur vererbte Einstellungen. Die Portfolio-Zugriffskontrolle ist aktiv, der Key sieht also nur einen Ausschnitt der Produkte. Welcher das ist, legt Dependency-Track über die Team-Zuordnung fest; der Manager kann das nur weiter einschränken, nie erweitern.
- **Aktualisierung:** beim Verbindungstest und per «Rescan» im Manager; Unterschiede (neu, verschoben, gelöscht) zeigt der Manager vor «Apply».
- **Im Baum sichtbar pro Knoten:** Modus je Tool-Gruppe, effektive Rechte und Anzahl Leaves; geerbte Werte blass.
- **Für die KI:** Jedes Ergebnis nennt den Hierarchie-Pfad, z. B. «Atlas / Alpha / Alpha 3.2»; Abfragen können auf einen Knoten eingeschränkt werden und gelten dann für alle Leaves darunter.

## Tool-Gruppen und Tools

Fünf Gruppen, davon schreibt nur «Triage write»; alle anderen lesen. Jedes Tool nimmt optional `connection`, sonst gilt die Standard-Verbindung.

| Gruppe | Use Case | Tools | Standard |
|---|---|---|---|
| System | – | `dtrack_list_connections`, `ping` | immer Allowed, nicht einstellbar |
| Search | 1 | `dtrack_get_vulnerability`, `dtrack_find_affected`, `dtrack_find_component` | Allowed |
| Findings | 2 | `dtrack_get_hierarchy`, `dtrack_get_project_versions`, `dtrack_get_findings`, `dtrack_diff_findings` | Allowed |
| Policies | 2 | `dtrack_get_policy_violations` | Allowed |
| Triage read | 3 | `dtrack_get_analysis`, `dtrack_find_related_analyses` | Allowed |
| Triage write | 3 | `dtrack_set_analysis`, `dtrack_copy_analysis` | Blocked; pro Produkt auf Ask stellen |

### Search

| Tool | Eingabe | Ausgabe |
|---|---|---|
| `dtrack_get_vulnerability` | ID (CVE, GHSA, OSV …) | Beschreibung, CVSS v3/v4, EPSS, CWE, Aliase, Referenzen |
| `dtrack_find_affected` | ID, `includeAliases` (Standard true), `activeOnly` (Standard true) | Pro Treffer: Projekt, Version, Komponente mit Version, unter welcher ID gefunden, Bewertungsstand, unterdrückt ja/nein |
| `dtrack_find_component` | Name, Gruppe oder purl, optional Version | Projekte und Versionen, die diese Komponente enthalten, für Fälle ohne CVE-Nummer |

`dtrack_find_affected` sucht immer auch unter den Aliasen, weil dieselbe Lücke teils als CVE und teils als GHSA geführt wird.

### Findings

| Tool | Eingabe | Ausgabe |
|---|---|---|
| `dtrack_get_hierarchy` | optional Knoten, Tiefe, Namensfilter, Tag | Baum der sichtbaren Projekte mit Pfad; je Leaf Version, letzter SBOM-Import, Anzahl Findings je Schwere |
| `dtrack_get_project_versions` | Projektname oder Knoten | Alle Versionen bzw. Leaves, neueste zuerst, mit aktiv ja/nein |
| `dtrack_get_findings` | Leaf oder Knoten, Filter Schwere, Bewertungsstand, `includeSuppressed`, `fields`, Paging | Findings mit Pfad, Komponente, Lücke, Schwere, EPSS, Bewertungsstand |
| `dtrack_diff_findings` | zwei Leaves, z. B. Release A und B | Neu, weggefallen, gleich geblieben; bei gleich gebliebenen, ob die Bewertung übereinstimmt |

Grosse Mengen wie beim Polarion-Server: `dtrack_get_findings` liefert standardmässig nur ID, Komponente, Schwere und Stand; Details per `fields` oder `dtrack_get_analysis`. Kein Caching im Server.

### Triage read

| Tool | Eingabe | Ausgabe |
|---|---|---|
| `dtrack_get_analysis` | Projekt + Version, Komponente, Lücke | Status, Begründung, Reaktion, Details, unterdrückt, komplette Kommentar-Historie mit Zeit und Autor, Stand-Kennung für den Überschreibschutz |
| `dtrack_find_related_analyses` | Lücke, Projektname | Dieselbe Lücke in allen Versionen dieses Produkts, je Version mit Komponente und aktueller Bewertung |

### Triage write

| Tool | Eingabe | Wirkung |
|---|---|---|
| `dtrack_set_analysis` | Liste von Findings mit neuen Werten für Status, Begründung, Reaktion, Details, Kommentar, unterdrückt, plus gelesener Stand je Finding; `dryRun` | Setzt die Bewertung einzeln oder im Paket |
| `dtrack_copy_analysis` | Lücke, Quell-Projekt + Version, Ziel-Leaves oder «alle Leaves unter Knoten X», `overwrite` (Standard: nur leere oder «in triage»); `dryRun` | Übernimmt die Bewertung der Quelle auf die Ziel-Versionen, Details siehe Abschnitt Versionen |

Erlaubte Werte, gegen die der Server vor dem Senden prüft (aus der Dependency-Track-API, bei der Umsetzung gegen die OpenAPI der eigenen Instanz abgleichen):

| Feld | Werte |
|---|---|
| Status | `NOT_SET`, `IN_TRIAGE`, `EXPLOITABLE`, `FALSE_POSITIVE`, `NOT_AFFECTED`, `RESOLVED` |
| Begründung | `CODE_NOT_PRESENT`, `CODE_NOT_REACHABLE`, `REQUIRES_CONFIGURATION`, `REQUIRES_DEPENDENCY`, `REQUIRES_ENVIRONMENT`, `PROTECTED_BY_COMPILER`, `PROTECTED_AT_RUNTIME`, `PROTECTED_AT_PERIMETER`, `PROTECTED_BY_MITIGATING_CONTROL` |
| Reaktion | `CAN_NOT_FIX`, `WILL_NOT_FIX`, `UPDATE`, `ROLLBACK`, `WORKAROUND_AVAILABLE` |

Regeln: Eine Begründung ist nur mit Status `NOT_AFFECTED` zulässig, sonst Fehler. Wer `NOT_AFFECTED` oder `FALSE_POSITIVE` setzt, muss Details mitgeben, damit die Entscheidung später nachvollziehbar ist.

### Policies

Policy-Verstösse werden nur gelesen; Bewertungen von Verstössen setzt der Server nicht.

| Tool | Eingabe | Ausgabe |
|---|---|---|
| `dtrack_get_policy_violations` | Leaf oder Knoten, Filter Art (Lizenz, Sicherheit, Betrieb), Stufe (Info, Warn, Fail), `includeSuppressed`, Paging | Verstösse mit Pfad, Komponente, Policy und Bedingung, Stufe, vorhandene Bewertung |

## Freigabe-Modell

Ohne weitere Einstellung liest die KI überall und schreibt nirgends: «Triage write» steht auf der Verbindung auf Blocked. Wer Bewertungen erlauben will, stellt die Gruppe auf einem Produkt-Knoten auf Ask; das gilt dann für alle Releases darunter. Einen eigenen Schreibschalter gibt es nicht.

**Modi**

| Modus | Wirkung |
|---|---|
| Allowed | Läuft sofort, auch wenn der Manager nicht läuft |
| Ask | Freigabe-Fenster mit Allow und Deny; ohne Antwort nach 2 Minuten abgelehnt; läuft der Manager nicht, sofort abgelehnt |
| Blocked | Wird nicht ausgeführt; für alle Projekte gesperrt heisst, das Tool fehlt in der Tool-Liste |

**Ebenen:** Gruppe → Tool → Verbindung → jede Stufe der Produkthierarchie → Leaf, auf Verbindung, Knoten und Leaf jeweils pro Gruppe oder pro Tool. Die tiefste gesetzte Ebene gilt, ein blasser Modus ist geerbt. Effektiv gilt der restriktivste Wert aus Ebenen, effektivem Recht und Sichtbarkeit (Blocked vor Ask vor Allowed). Ein Modus kann Rechte nur einschränken.

**Effektive Rechte pro Projekt** (Ja, Nein, n/a, ?), geprüft beim Verbindungstest:

| Recht in Dependency-Track | Nötig für | Bei «Nein» |
|---|---|---|
| `VIEW_PORTFOLIO` | Projekte, Hierarchie, Komponenten | alle Tools des Projekts gesperrt |
| `VIEW_VULNERABILITY` | Findings und Bewertungen lesen | Search, Findings, Triage read gesperrt |
| `VIEW_POLICY_VIOLATION` | Policy-Verstösse lesen | Policies gesperrt |
| `VULNERABILITY_ANALYSIS_UPDATE` | Bewertungen setzen | Triage write gesperrt |

Für das Schreiben genügt das feine Recht `VULNERABILITY_ANALYSIS_UPDATE`; das grobe `VULNERABILITY_ANALYSIS` zählt auch als «Ja», darf aber zusätzlich VEX-Dokumente verwalten und ist deshalb nicht die Empfehlung.

n/a und ? schränken nicht ein, Dependency-Track entscheidet beim Aufruf. Hat die Instanz Portfolio-Zugriffskontrolle aktiv, sieht der API-Key nur die freigegebenen Projekte; fehlende Projekte erscheinen dann gar nicht erst.

**Neue Projekte:** Neue Knoten und Leaves aus dem Rescan erben beim «Apply» die Einstellungen ihres Eltern-Knotens; ohne gesetzten Wert gilt Lesen = Allowed, Triage write = Blocked. Mehr Rechte schalten nie automatisch Schreiben frei; weniger Rechte sperren sofort. Wird ein Leaf in Dependency-Track verschoben, gelten ab dem nächsten Rescan die Werte des neuen Pfads, eigene Ausnahmen am Leaf bleiben.

## Freigabe-Ablauf, Protokoll, API-Key

**Freigabe-Ablauf**

- Server und Manager sprechen über eine Named Pipe mit der SID im Namen, Zugriff nur für den aktuellen Benutzer; kein Netzwerk-Port.
- Bei Ask schickt der Server Client, Tool, Verbindung, Projekte und eine Zusammenfassung, z. B. «Claude Code wants to set ‹not affected› for CVE-2024-1234 in 5 versions of Alpha», darunter pro Finding Version, Komponente und alt → neu je Feld. Kommentar- und Detailtext erscheinen nur im Fenster, nie im Protokoll.
- Allow führt aus, Deny liefert «Denied by the user».
- Jede Server-Instanz meldet sich beim Manager an (Client, PID, Start, letzter Aufruf); Stop, Resume und Restart im Manager wirken auf alle Instanzen.

**Protokoll:** jeder Aufruf mit Zeit, Client, Tool, Verbindung, Projekt und Version, Dauer, Anzahl Findings und Ergebnis (OK, Fehler, denied, blocked, waiting for approval); eine Datei pro Tag unter `%LOCALAPPDATA%\DTrackMcpData\logs`; keine Keys, keine Kommentartexte, CVE-IDs erlaubt; 30 Tage Aufbewahrung; CSV-Export. Zusätzlich hält Dependency-Track jede Bewertungsänderung selbst in der Kommentar-Historie des Findings fest.

**API-Key und Übertragung**

- Ein Dependency-Track-API-Key pro Verbindung, mit DPAPI (CurrentUser) verschlüsselt, nach dem Speichern nicht mehr anzeigbar, nur ersetzbar. Die KI und die Client-Konfiguration sehen nie einen Key.
- Der Key gilt für den ganzen Bereich, nicht für eine Person; Dependency-Track kann eine Bewertung deshalb keinem Menschen zuordnen. Der Server hängt darum an jede Änderung automatisch einen Kommentar mit Windows-Benutzer, Client und Zeit an, z. B. «Set by trosin via Claude Code (DTrack MCP)». Das lokale Protokoll hält dasselbe fest.
- Nur HTTPS, Firmen-Zertifikate aus dem Windows-Zertifikatsspeicher.
- Lesende Tools rufen nur lesende Endpunkte auf; den Schreib-Endpunkt für Bewertungen ruft nur der Code der Triage-write-Tools auf, ein Test prüft das.
- Keine Abhängigkeit unter GPL oder AGPL.

## Versionen und Übernahme von Bewertungen

Eine Bewertung wird nie still überschrieben: Bei mehr als einem Finding gibt es immer erst eine Vorschau, und jedes Ziel, das sich seit dem Lesen geändert hat, wird übersprungen und gemeldet.

Ablauf `dtrack_copy_analysis`:

1. Quelle lesen: Bewertung der Lücke in der Quell-Version.
2. Ziele ermitteln: dieselbe Lücke in den gewählten Ziel-Projekten, entweder ausdrücklich genannte Leaves oder alle Leaves unter einem Hierarchie-Knoten, auch unter Aliasen.
3. Vorschau (`dryRun` Standard true): pro Ziel Version, Komponente mit Version, alter und neuer Wert je Feld, Ergebnis-Erwartung; liefert eine Vorschau-ID.
4. Ausführen mit der Vorschau-ID; im Modus Ask erst nach Allow im Freigabe-Fenster.
5. Antwort pro Ziel: übernommen, übersprungen mit Grund, fehlgeschlagen; Auftrags-ID für das Protokoll.

Gründe für «übersprungen»:

| Grund | Bedeutung |
|---|---|
| already assessed | Ziel hat schon eine Bewertung ausser `NOT_SET` oder `IN_TRIAGE`, und `overwrite` ist nicht gesetzt |
| changed since read | Bewertung wurde seit der Vorschau geändert |
| not present | Lücke kommt in dieser Version nicht vor, oder die Version ist nicht mehr in Dependency-Track |
| component differs | Betroffene Komponente hat in der Ziel-Version eine andere Version als in der Quelle; Übernahme nur mit `allowComponentChange` |
| blocked | Triage write ist im Ziel-Projekt Blocked |

Zum letzten Punkt: Bei «nicht betroffen, Code nicht erreichbar» kann eine andere Komponenten-Version die Begründung ungültig machen, deshalb ist das bewusst eine Hürde. Der übernommene Datensatz bekommt automatisch einen Kommentar «Copied from &lt;Produkt&gt; &lt;Version&gt; via MCP».

Obergrenze pro Auftrag: 100 Findings (einstellbar im Manager).

## Offene Punkte

Keine. Alle Punkte sind geklärt; als Nächstes folgt die OpenSpec-Spezifikation auf Basis dieses Konzepts.

## Quellen

- [Breaking changes in v5 (Dependency-Track-Doku)](https://dependencytrack.github.io/docs/next/reference/api/v5-breaking-changes/)
- [Permissions (Dependency-Track-Doku)](https://dependencytrack.github.io/docs/next/reference/permissions/)
- [Dependency-Track 5.2.0 Is Out](https://dependencytrack.org/news/dependency-track-5-2/)
- [OWASP: Dependency-Track 5.0 allgemein verfügbar](https://owasp.org/blog/2026/06/09/dependency-track-v5.html)
- [Dependency-Track Doku-Entwurf zu Findings und Bewertungen](https://github.com/DependencyTrack/docs/pull/135/files)
- [dtrack-mcp, bestehender Community-Server als Referenz](https://pypi.org/project/dtrack-mcp/)
