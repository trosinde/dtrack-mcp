# Design

## Decisions

**Two steps.** A dry run builds a `WritePreview` (targets with values before and after, skip reasons, comment) and
keeps it in the server process; the answer returns `previewId`, `validUntil`, `mode` and the call to make next.
Executing takes the preview once (`PreviewStore.Take`) – a preview cannot run twice and expires after
`PreviewMinutes`. A single finding may be written directly; more than one always needs the dry run.

**Overwrite protection.** Each target keeps the stamp seen at the dry run (or passed by the AI). `WriteEngine`
reads every analysis again right before the PUT and skips a target whose stamp changed ("changed since read").
A PUT is never repeated, also not after a timeout or a 5xx.

**Permissions.** The dry run drops targets that are Blocked (skip reason "blocked") and lets Ask pass; the execute
step asks once for all Ask targets with a `WriteApproval`. The copy source is only read and checked with the
Triage read permission.

**Records.** The audit log gets step ("dry run", "execute"), preview ID, job ID and counts. A job file
`jobs\<jobId>.json` keeps per finding the key, path, result, reason and state before and after – never the comment
or details text. Jobs older than 30 days are deleted at server start.

**Write guard.** `WriteGuardTests` scans `src/` and fails when any file other than `DTrackWriter.cs` sends a
writing request or when `DTrackWriter` calls anything but `api/v1/analysis`.
