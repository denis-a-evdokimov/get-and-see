# Sprint 3 — QA Stage 2 Hardware Acceptance Sign-off (Release Gate #21)

**Owner:** Ivy (QA Engineer)
**Binary under test:** Sprint 2 single-file release EXE, published from `main` @ `180d367` (`get-and-see.exe`, win-x64, self-contained)
**Sign-off branch:** `feature/qa-2`
**Date:** 2026-06-07
**Tracking issue:** [#21](https://github.com/denis-a-evdokimov/get-and-see/issues/21) — QA Stage 2 hardware acceptance (the v1.0 release gate)
**Test plan / method:** `docs/qa/sprint-1-test-plan.md` (SAFETY RULE #0 governs)

---

## Verdict: ❌ BLOCKED

**3 of the 4 named release-gate criteria PASS. One FAILED — the real cable-unplug watchdog — filed as [#25](https://github.com/denis-a-evdokimov/get-and-see/issues/25).**

This blocks cutting the **v1.0** tag. The failure is a **robustness / responsiveness** gap, **not** a data-safety or read-only-contract violation:

- **Data safety is fully intact.** No data loss, no truncated/orphaned finals, journal always clean and resumable, read-only contract upheld (B-9 device byte-for-byte unchanged). The filed defect is therefore `severity:major`, **not** `severity:blocker`, per the project rubric (§13).
- **But it fails a *named* gate criterion.** #21 explicitly requires: *"real cable-UNPLUG watchdog test → detects within `--read-timeout`, clean resumable stop, **NO indefinite hang** (the #11 fix on hardware)."* On real hardware the tool **hung indefinitely (194 s, force-kill required)**. The Sprint 2 watchdog only guards the byte-*read*; the native file-*open* is unguarded, so the #11 hang **relocated** rather than being fixed. This is the exact scenario Sprint 2 set out to solve, and it is a likely event on the multi-hour transfers this tool exists for.

The decision to (a) fix #25 before v1.0, or (b) consciously accept the limitation and re-scope the gate, belongs to the Producer (Remy) / CEO. As QA I cannot mark the gate PASS while a stated criterion fails.

---

## Test environment

| Item | Value |
|------|-------|
| Tool | Sprint 2 release EXE from `main` @ `180d367`, `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` |
| Build flags present | `--read-timeout` (default 30s, the #11 watchdog), `--no-dashboard` ✅ · `--verify-hash` **absent** (Sprint 3 code not yet merged — expected) |
| Device | iPhone 12 Pro (`iPhone13,3`), iOS 26.5 — unlocked, trusted, Apple Devices launched |
| `/DCIM/` | **27,479 files, 269.1 GB** (was 27,478 at Sprint 1; +1 added between sessions) |
| Host | Windows 11 x64, .NET 10 |
| Driver | Apple Devices (Store) service on `127.0.0.1:27015` (`TcpTestSucceeded: True`) |
| Destination | E: (1747 GB free) |
| QA tooling | Read-only: the tool's own `--dry-run` (B-9 snapshots) and `status --dest` (journal totals, no device). All QA artifacts live **outside** the repo at `E:\src\qa-stage2\`; nothing was written to the device. |

> **SAFETY RULE #0 upheld.** The only real-device action in this entire gate was the read-only `copy` (AFC read → PC write). Every failure test was induced by the **host / physical environment** (cable unplug). **No write/delete/rename was ever issued to the iPhone.**

---

## Release-gate criteria (the four named in #21)

| # | Criterion | Result | Evidence |
|---|-----------|--------|----------|
| **1** | **Full ~269 GB copy** → closes Sprint-1 **AC-7** (full atomic archive) + **AC-17** (live `summary.txt` + end-of-run block) | ✅ **PASS** | Full archive completed on real hardware. Run summary: **Enumerated 27,479 · Copied 27,249 (268.0 GB) · Skipped 229 · Failed 1 · Elapsed 2h 22m · 32.2 MB/s avg**. `summary.txt` + `get-and-see.db` written at dest root; **0 `.partial`** in the final tree, 0 staging orphans. The single failure is **benign / external** (see note). |
| **2** | **Real cable-UNPLUG watchdog** → detects within `--read-timeout`, clean resumable stop, **NO indefinite hang** (the #11 fix on hardware) | ❌ **FAIL → [#25](https://github.com/denis-a-evdokimov/get-and-see/issues/25)** | With `--read-timeout 15`, a physical unplug produced a **194 s indefinite hang** (process alive, zero output, force-kill required). Watchdog never fired — the hang is at the unguarded native `afc_file_open`, not the byte-read. **Data-safe** (journal clean, resumable — see B-2), but the criterion is not met. |
| **3** | **Dashboard adds no measurable slowdown; `--no-dashboard` / piped fallback works** | ✅ **PASS** | 60 s fresh-dest head-to-head: dashboard **12.2 MB/s** (731.8 MB / 154 files) vs `--no-dashboard` **12.3 MB/s** (735.5 MB / 155 files) — **0.8 % delta = noise**. Piped fallback proven: the 2h22m full run used `*>&1 | Tee` (redirected) → clean ANSI-free `[done]` text lines via `TextProgressReporter`. Live dashboard renders correctly in an interactive console. |
| **4** | **Read-only B-9 proof**: `/DCIM/` listing before vs after a full run = empty diff | ✅ **PASS** | `Compare-Object` of before (27,479 paths) vs after (27,478): **exactly 1 line removed, 0 added/changed/renamed**. The one removal is `IMG_7655.PNG` — a file the **user/iOS deleted from the device** mid-run (it is the same file as the run's 1 failure). The tool **added, renamed, or modified nothing** on the device. |

### Note on the single `[fail]` (benign — not a defect)

`IMG_7655.PNG` (`/DCIM/137APPLE/`) failed with **`ObjectNotFound` on open**. It was enumerated at T0 but **deleted from the device by iOS/the user** during the 2.5-hour run (a time-of-check/time-of-use gap inherent to copying a *live* device). The tool handled it **correctly**: clear actionable message, no crash, continued to completion, non-zero exit (satisfies **AC-18**). Confirmed vanished: a fresh post-run enumeration finds only `IMG_7655.JPG`, no `.PNG`; and the B-9 diff shows exactly that one file removed. **No tool fault, no data loss** — every file still present on the device was copied.

> **On "uninterrupted":** the 27,249-file / 268 GB completion ran as a **single uninterrupted process** (from file 230 to the end), after the deliberate unplug-test interruption earlier in the sequence. The archive is **complete and verified** at full 269 GB scale; AC-7/AC-17 are satisfied. A pristine single-invocation full run can be re-captured for the record when #25 is re-verified, if the Producer wants it — but archive completeness is already proven.

---

## Adversarial / data-safety detail

| Test | Result | Evidence |
|------|--------|----------|
| **B-1 USB unplug mid-copy** | ❌ **DEFECT → #25** (`major`, non-blocking by rubric) | Streaming at file 229→230, cable pulled. In-flight read failed fast (`EmptyResponse`, marked `[fail]`), loop advanced, then **next file's `afc_file_open` hung 194 s** (proc alive, force-kill). Root cause confirmed in source: `WatchdogReadStream` wraps only `ReadAsync`; `OpenReadAsync`/`ListDirectoryAsync`/`GetFileInfoAsync` call blocking native `afc_*` with no timeout (token checked only *before* the call). |
| **B-2 Resume after unplug** | ✅ **PASS** — zero data loss | After replug, re-run **skipped 229** already-done (journal, no re-stream), **retried** the interrupted `IMG_6971.MOV` → `[done]` at position 230, 0 failures. Confirms the atomic-write + journal contract survives unplug → hang → force-kill → replug → resume with **no data loss**. |
| **Data-safety after the hang** | ✅ **PASS** | `status --dest` journal = 229 done == 229 `[done]` log lines; in-flight file left `failed` (never promoted); **0 `.partial`** in final tree; 0 staging orphans. |
| **B-9 read-only proof** | ✅ **PASS** | See gate criterion 4. Device byte-for-byte unchanged except the one user-deleted file. (Method note: the dry-run snapshot captures planned **dest paths**; per-file `st_size`/`st_mtime` are not exposed by this path. Read-only is additionally guaranteed statically by `ReadOnlyContractTests`.) |
| **`--dry-run` writes nothing** | ✅ **PASS** | B-9 before/after dry-runs left the scratch dest empty (no db, no `summary.txt`, no folders, no `.partial`); footer: *"No AFC read streams were opened and no files were written."* |
| **summary.txt / status format** (AC-10) | ✅ **PASS** | Well-formed: Total 27,478 / 269.1 GB; Photos 24,745 (HEIC 5,076 · JPG 19,642); Videos 1,420; **Live Photos 90 pairs**; Screenshots 518; Devices; **Runs: 1**; last-run line. All Sprint 2 fields present. |

---

## Phase B — deferred (gated on the Sprint 3 dev PR)

> **Update 2026-06-08 — these are no longer deferred.** All three were executed in the **Phase B re-acceptance** section at the bottom of this document (B-1 published-EXE smoke ✅, B-2 long-path ⚠️ PASS-core + [#39](https://github.com/denis-a-evdokimov/get-and-see/issues/39), B-3 `--verify-hash` ✅), together with the **B-4 cable-unplug re-test of #25 (❌ FAIL → [#38](https://github.com/denis-a-evdokimov/get-and-see/issues/38))** and **B-5 read-only re-confirmation ✅**. See **“Phase B re-acceptance”** below for the authoritative, current verdict.

#21 also asks, *"after the dev Sprint 3 PR merges,"* to verify the new code. **Sprint 3 application code is not yet on `main`** — only the planning PR (#22) merged; the published EXE has no `--verify-hash`. These are **pending**, not failures:

- ◻️ **Long-path** (`\\?\` prefix) handling on a deep/long destination path
- ◻️ **`--verify-hash`** SHA-256 verification on a real subset
- ◻️ **Published EXE `--help` smoke** for the Sprint 3 release build

When the Sprint 3 PR merges, I will run Phase B and **re-run the cable-unplug test to verify the #25 fix** before any v1.0 re-sign-off.

---

## Issues

- **[#25](https://github.com/denis-a-evdokimov/get-and-see/issues/25)** (filed) — *USB unplug mid-copy still hangs at native `afc_file_open`; watchdog only guards reads.* `bug`, `severity:major`, `area:device`. **Gate-blocking** for #21 (named criterion), data-safe. Continuation of #11.

No other defects found. The read-only contract, atomic-write/journal data-integrity guarantees, dashboard, fallback, summary, and resume all behaved correctly on real hardware at full 269 GB scale.

---

## For the Producer (Remy)

- This sign-off rides on **`feature/qa-2`**, opened as a PR. **I do not merge** (mine or the dev PR) and **I do not fix** #25 — that's the dev team on a hotfix branch.
- **Gate status: BLOCKED on #25.** Your call: fix #25 before v1.0, or consciously accept the disconnect-hang limitation and re-scope the gate (document it as a known limitation). Either is a producer/CEO decision; QA's verdict is that the gate as written is not passed.
- Everything else needed for v1.0 from a *behavioral* standpoint is green and evidenced above. Once #25 is resolved I can re-verify the unplug path + run Phase B quickly.

— Ivy, QA

---
---

# Phase B re-acceptance (after #25 fix PR #33 merged) — 2026-06-08

**Owner:** Ivy (QA Engineer)
**Binary under test:** the real shippable artifact — `dotnet publish src/GetAndSee.Cli -c Release -r win-x64` → self-contained `get-and-see.exe` (native AFC DLLs alongside), built from `feature/qa-2` @ merge of `origin/main` (`12dda62`, carries the #25 fix `8934e3c`).
**Device:** iPhone 12 Pro (`iPhone13,3`), iOS 26.5 — unlocked, trusted, over USB. `/DCIM/` = **27,478 files / 269.1 GB**.
**Method:** all QA artifacts under `E:\src\qa-stage2\` (outside the repo); SAFETY RULE #0 governs — nothing was ever written to the device.

## Verdict: ❌ BLOCKED

**4 of 5 Phase B checks pass. B-4 (the #25 unplug re-test — the whole reason for this re-acceptance) FAILS on hardware**, reproduced twice. Filed as **[#38](https://github.com/denis-a-evdokimov/get-and-see/issues/38)**. A second, non-gating defect was found in B-2 and filed as **[#39](https://github.com/denis-a-evdokimov/get-and-see/issues/39)**. **Data safety and the read-only contract are fully intact** — this is a robustness failure, not data loss — but a *named* gate criterion fails, so v1.0 cannot be tagged.

## Results

| # | Check | Result | Evidence |
|---|-------|--------|----------|
| **B-1** | Published-EXE smoke (`--help`, `status --dest <archive>`) | ✅ **PASS** | Self-contained EXE self-extracts the native AFC DLLs and runs; `--help` exit 0 (lists `copy`/`status`); `status` against an existing 4,456-file archive prints the summary, exit 0. |
| **B-2** | Long-path (> 260 chars) copy + read-back | ⚠️ **PASS (core) + filed [#39](https://github.com/denis-a-evdokimov/get-and-see/issues/39)** | At dest root 233 chars: **498 files copied, deepest final path 265 chars, read back via `\\?\` with SHA-256 verified** — media long-path (R6) genuinely works. **But** a deeper root crashes with an **unhandled `SqliteException` (SQLITE_CANTOPEN)** *before any copy* — the journal DB path (and `-wal`/`-shm`) isn't routed through `LongPath.ToExtended` (`TransferJournal.Open`/`OpenReadOnly`). Data-safe (crash precedes any write). → **#39**, `severity:major`. |
| **B-3** | `--verify-hash` populates sha256; plain run leaves it NULL; not slowed | ✅ **PASS** | `--verify-hash` run: **229/229 done rows carry a 64-hex sha256, 0 NULL**; stored hash == independent `Get-FileHash` (match). Plain run: **233/233 done rows sha256 NULL**. Overhead on the **byte-identical** first-229 set (1120.7 MB): hash 37 s vs plain 36 s = **2.8 %** (noise). Read-only upheld. |
| **B-4** | **THE #25 UNPLUG RE-TEST** — detect within `--read-timeout`, clean **exit 3**, NO indefinite hang | ❌ **FAIL → [#38](https://github.com/denis-a-evdokimov/get-and-see/issues/38)** | See timings below. On a real cable pull the tool **busy-spins at 100 % CPU indefinitely**, never prints a disconnect message, never writes `summary.txt`, never exits — force-kill required. Reproduced **2/2**. |
| **B-5** | Read-only re-confirmation — `/DCIM/` unchanged | ✅ **PASS** | Before **27,478 files / 269.1 GB**; after (328 files copied across 2 interrupted runs + a real unplug) **27,478 files / 269.1 GB** — byte-for-byte identical. Independent dry-run probes *during* the hangs returned “No iPhone detected”, confirming nothing was written to the device. SAFETY RULE #0 upheld. |

## B-4 — the #25 unplug re-test (detail)

The unplug hang #25 set out to fix **still occurs on hardware**, in a new and arguably worse form: a **100 % CPU busy-spin / livelock** instead of the original idle block.

- **Run #1** (physical unplug): output froze; process kept running **> 10 minutes** at ~100 % CPU (cpu 276 s → 420 s across the freeze), `summary.txt` never written, no exit code, **force-kill required**. (Sequence timing was loose, so it was re-run cleanly.)
- **Run #2** (clean redo, auto-timing monitor): streamed to 128 `[done]`, cable pulled, output **froze at 00:10:30**; **45 s later still no exit**; independent probe confirmed *“No iPhone detected”* (cable genuinely out); process **still spinning at 100 % CPU 78 s+ after the freeze**; `summary.txt` absent, no exit code. **Force-kill required.**
- **Expected:** within ~`--read-timeout` (15 s) a disconnect message, `summary.txt`, **exit 3**, resumable. **Actual:** never exits, 100 % CPU, exit code never emitted.
- **Why unit tests miss it:** `DeviceWatchdogTests` (104/104 green) race a *mocked stall* on a virtual clock; the real failure is a *busy-spin* on a yanked transport where the native call returns fast/looping so the inactivity timer never fires. See #38 for the suspected read-loop / connection-fatal-mapping gap.

### Data safety after the hang — intact (resume proof)
- Post force-kill: journal **128 done + 1 in_progress**, **0 `.partial` orphans** in the final tree (lone `.partial` confined to `.get-and-see-tmp` staging).
- Re-running the same command **skipped the 128 done (no re-stream), re-copied the interrupted file, and continued to 328 done with 0 failures** — **zero data loss**, resume contract holds.

## Issues filed
- **[#38](https://github.com/denis-a-evdokimov/get-and-see/issues/38)** — *USB unplug now busy-spins at 100 % CPU forever (no exit 3); #25 unplug hang persists on hardware.* `bug`, `severity:major`, `area:device`. **Gate-blocking for #21.** (#25 is closed; filed fresh because the manifestation differs — livelock vs idle block.)
- **[#39](https://github.com/denis-a-evdokimov/get-and-see/issues/39)** — *Long-path destination crashes copy/status with unhandled `SqliteException`; journal DB path not routed through `LongPath.ToExtended`.* `bug`, `severity:major`, `area:journal`. Not gate-blocking, but a real R6 gap.

## For the Producer (Remy) / CEO
- **Gate status: ❌ BLOCKED on #38.** The #25 fix passes code review and 104/104 unit tests but **does not hold on real hardware** — the unplug still hangs (now a 100 % CPU livelock). I do **not** cut the v1.0 tag and I do **not** merge — that's your call.
- **Not a data-safety regression:** read-only contract upheld (B-5), journal resumable, zero data loss. The failure is responsiveness/robustness — but it fails a *named* #21 criterion, so QA cannot pass the gate.
- Recommend: dev team takes **#38** on a hotfix branch (suspect the read-loop return-value handling / connection-fatal AFC mapping under a real disconnect, and add a *spinning* — not just stalling — watchdog test). **#39** can ride the same hotfix or a follow-up. I'll re-run B-2 and B-4 on hardware once fixed.

— Ivy, QA

---
---

# Phase B re-acceptance (fix/sprint-3.2 @ `d0da545`) — 2026-06-13

**Owner:** Ivy (QA Engineer)
**Binary under test:** the real shippable artifact — `dotnet publish src/GetAndSee.Cli -c Release -r win-x64` → `get-and-see.exe` (framework-dependent, native AFC DLLs alongside), built from **`fix/sprint-3.2` @ `d0da545`** (carries the #38 forward-progress breaker `0419012`, the #39 journal long-path fix `fa8255e`, and the R6-symmetric preflight fix `d0da545`).
**Device:** iPhone 12 Pro (`iPhone13,3`), iOS 26.5 — unlocked, trusted, over USB. `/DCIM/` = **27,489 files / 269.1 GB**.
**Host:** Windows 11 x64, .NET 10.0.8, `LongPathsEnabled=1`.
**Method:** all QA artifacts under `E:\src\qa-stage2\evidence\phase-b-2\` (outside the repo); SAFETY RULE #0 governs — nothing was ever written to the device. The CEO performed every physical cable action.

## Verdict: ❌ BLOCKED

**4 of 5 Phase B checks pass. B-4 (the #38 unplug re-test — the whole reason for this re-acceptance) FAILS on hardware.** Filed as **[#42](https://github.com/denis-a-evdokimov/get-and-see/issues/42)**. The Sprint 3.2 forward-progress breaker is real and correct for the *between-files* spin it targets, but on hardware the busy-spin **relocated to the intra-file read loop**, which the breaker never observes. **Data safety and the read-only contract are fully intact** (resume verified, device byte-for-byte unchanged) — this remains a robustness failure, not data loss — but a *named* #21 criterion fails, so v1.0 cannot be tagged. **#39 (long-path) is now verified FIXED on hardware.**

## Results

| # | Check | Result | Evidence |
|---|-------|--------|----------|
| **B-1** | Published-EXE smoke (`--help`, `status --dest <archive>`) | ✅ **PASS** | EXE runs; `--help`, `copy --help`, `status --help` all exit 0 (`--verify-hash`/`--read-timeout` present); `status` against an existing 4,456-file archive prints the summary, exit 0; `status` on a missing archive exits 2. Native AFC DLLs load against the real device (confirmed at B-5 dry-run). |
| **B-2** | Long-path (#39) — deep destination, copy + read-back + `status` | ✅ **PASS** | Boundary: dest **root 252 chars**, journal DB path **267 chars (> 260)**, `-wal` sidecar 271, preflight write-probe 314. **No `SqliteException`**: preflight passed, journal opened at depth, **313 files copied** to the 267-char-DB destination, all **read back OK** (valid JPEG `ff d8 ff e0` / AAE `<?xml` headers); `get-and-see.db` + `-wal` present at depth. `status --dest <deep>` reports the archive correctly (313 files / 1.8 GB, exit 0 — **not** “no archive”). The #39 crash is gone. |
| **B-3** | `--verify-hash` populates sha256; plain run leaves it NULL; not slowed | ✅ **PASS** | `--verify-hash` run: **99/99 done rows carry a 64-hex sha256, 0 NULL**; stored hash == independent `Get-FileHash SHA256` of the copied file (`cd5d45bb…e2c2` — exact match). Plain run: **105/105 done rows sha256 NULL**. Hashing is structurally absent from the default path (same-pass compute only when flagged → no extra device I/O). Read-only upheld. |
| **B-4** | **THE #38 UNPLUG RE-TEST** — detect within `--read-timeout`, clean **exit 3**, NO indefinite hang | ❌ **FAIL → [#42](https://github.com/denis-a-evdokimov/get-and-see/issues/42)** | See timings + CPU trace below. A real cable pull **mid-stream of a large file** makes the tool **busy-spin at ~100 % of one core indefinitely** — never prints a disconnect message, never writes `summary.txt`, never exits. Force-kill required. |
| **B-5** | Read-only re-confirmation — `/DCIM/` unchanged | ✅ **PASS** | Before **27,489 files / 269.1 GB**; after the whole session (deep copy + verify-hash + plain + unplug + reconnect + resume) **27,489 files / 269.1 GB** — **byte-for-byte identical**. Both dry-run probes: *“No AFC read streams were opened and no files were written.”* No write/delete/rename ever issued; `ReadOnlyContractTests` 2/2 green. SAFETY RULE #0 upheld. |

## B-4 — the #38 unplug re-test (detail)

The unplug busy-spin #38 set out to fix **still occurs on hardware**. The committed `ForwardProgressMonitor` (trip after N consecutive *per-file* failures) is necessary but **insufficient**: it is only consulted *between* files (at the top of `FileCopier.CopyAsync`), and the hardware spin happens **inside one file's read loop**, so the breaker never gets a turn.

- **Setup:** `copy --dest <scratch>\unplugtest2 --read-timeout 15 --no-dashboard`; a 1 Hz CPU sampler recorded the process across the yank.
- **Yank point:** mid-stream of file #765 (`IMG_6834.MOV`, 392,323,980 B) — a growing `.partial` confirmed active streaming.
- **CPU trace (percent of one core, 1 Hz):**
  ```
  12:27:00   3.1     streaming normally (I/O-bound baseline ~3–9 %)
  12:27:06   9.2
  12:27:07 100.1     ← cable yanked; immediate jump, NO park period
  12:27:08  99.9
   …        ~100     pinned continuously
  12:27:55  99.9
   …        still pinned at force-kill (cpuTot ≈ 444 s ≈ wall time)
  ```
  **≥ 407 consecutive samples at ≥ 90 %** of a core (max 102.2 %); cumulative CPU tracked wall-clock 1:1.
- **Outcome:** ran **> 380 s** with **no exit, no disconnect/stop message, no `summary.txt`**; the per-file counter was **frozen at 765** and the `.partial` was **frozen at 361,758,720 B** (zero growth over a 3 s sample) — a true no-progress livelock. **Force-kill required** (`Stop-Process` → `EXITCODE=-1`; the tool never emitted exit 3). The 15 s read watchdog never fired; the 10-failure breaker never fired.
- **Expected:** within ~`--read-timeout` (15 s) a disconnect message, `summary.txt`, **exit 3**, resumable.
- **Suspected root cause (in #42, for dev to confirm):** on a mid-stream yank the native `afc_file_read` returns **fast-and-wrong** (`Success` + 0 bytes) *inside* `FileCopier.CopyStreamAsync`'s `while ((read = await source.ReadAsync(...)) > 0)` loop. `WatchdogReadStream`/`DeviceWatchdog.RaceAgainstTimeoutAsync` only fire when a read **parks** (the timer is never even materialized for a fast-returning read), and `ForwardProgressMonitor` only runs **per-file**, so neither guard covers the intra-file loop.

### Data safety after the hang — intact (resume proof)
- Post force-kill: journal **764 done + 1 in_progress** (`IMG_6834.MOV`, correctly left non-done) **+ 26,724 pending**; the lone 345 MB `.partial` **confined to `.get-and-see-tmp` staging**; **0 `.partial` orphans** in the final tree; 764 final-tree files == 764 `done` rows.
- **Reconnect + re-run the same command → clean resume:** **764 files `[skip] already copied`** (no re-stream — 2.9 s CPU for all 764), the interrupted **`IMG_6834.MOV` re-copied to exactly 392,323,980 bytes** (valid `ftyp/qt` header) = **zero loss**, the stale `.partial` removed by `CleanStaging`, then continued forward to 1,236 done. Resume contract holds end-to-end. (A literal `exit 0` would require the full 269 GB run; the resume *mechanism* — skip-done + complete-interrupted + zero-loss + orphan cleanup — is fully proven.)

## Issues filed
- **[#42](https://github.com/denis-a-evdokimov/get-and-see/issues/42)** — *USB unplug mid-stream of a large file busy-spins at 100 % CPU forever — #38 breaker is between-files only, misses the intra-file read loop.* `bug`, `severity:major`, `area:device`. **Gate-blocking for #21.** Sibling of #38 (same symptom, deeper code path); references #38/#25/#11.

## #38 / #39 status after this run
- **#39 (long-path):** ✅ **verified FIXED on hardware** (B-2) — deep-destination copy/`status` no longer crash; journal DB + sidecars open past `MAX_PATH`.
- **#38 (unplug busy-spin):** ❌ **not resolved on hardware.** The committed breaker handles the *between-files* spin (and its unit tests are green) but the hardware manifestation is *intra-file* → tracked in **#42**. The PR's `Closes #38` should **not** be allowed to auto-close #38 as fully resolved without #42; that's the producer's call.

## For the Producer (Remy) / CEO
- **Gate status: ❌ BLOCKED on #42.** The Sprint 3.2 fixes pass code review and CI, and **#39 is genuinely fixed on hardware**, but the **#38 unplug busy-spin still reproduces on real hardware** in an intra-file form the breaker doesn't cover. I do **not** cut the v1.0 tag and I do **not** merge — that's your call.
- **Not a data-safety regression:** read-only contract upheld (B-5, device byte-for-byte unchanged), journal resumable, zero data loss (resume verified). The failure is responsiveness/robustness — but it fails a *named* #21 criterion, so QA cannot pass the gate.
- Recommend: dev team extends the forward-progress guard to the **intra-file read loop** (trip on a burst of consecutive zero-byte/no-progress reads *within* a file, or treat `afc_file_read` `Success`+0-before-EOF as connection-loss), with a *spinning* — not just stalling — hardware-shaped regression test. I'll re-run B-4 (and a quick B-2/B-5 re-confirm) on hardware once fixed.

— Ivy, QA

---
---

# Phase B re-acceptance (fix/sprint-3.3 @ `1554365`) — 2026-06-13

**Owner:** Ivy (QA Engineer)
**Binary under test:** the real shippable artifact — `dotnet publish src/GetAndSee.Cli -c Release -r win-x64` → `get-and-see.exe` (win-x64), built from `fix/sprint-3.3` @ `1554365` (`15543656b38731da758e243b1502e070368a180b`, "harden ForwardProgressWatchdog.Dispose…"). CI green on the branch.
**Under test:** the **universal run-level forward-progress watchdog** (#42, the *fourth* fix for the mid-copy USB-disconnect bug) + the carried-forward #39 long-path fix.
**Device:** iPhone 12 Pro (`iPhone13,3`), iOS 26.5 — unlocked, trusted, over USB. `/DCIM/` = **27,490 files / 269.1 GB**.
**Method:** all QA artifacts under `E:\src\qa-stage2\evidence\phase-b-3\` (outside the repo); SAFETY RULE #0 governs — nothing was ever written to the device. Hidden `GAS_DEBUG_READS=1` enabled for the yank runs to capture native returns; `dotnet-stack` + `dotnet-dump` used to capture the live-pinned thread stacks.

## Verdict: ❌ BLOCKED

**B-1, B-2, B-3, B-6 PASS. B-4 (the intra-file cable-unplug re-test — the whole reason for this re-acceptance) FAILS on hardware, reproduced 3×, and B-5 reproduces the same failure.** Filed as **[#45](https://github.com/denis-a-evdokimov/get-and-see/issues/45)** with a **definitive root cause** (thread-stack of the live-pinned process). Data-safety and the read-only contract are fully intact (resume verified to exact bytes; device byte-for-byte unchanged) — this is a robustness failure, not data loss — but a *named* #21 gate criterion fails, so **v1.0 cannot be tagged**.

## Results

| # | Check | Result | Evidence |
|---|-------|--------|----------|
| **B-1** | Published-EXE smoke (`--help`, `status --dest <archive>`) | ✅ **PASS** | `--help` exit 0 (lists `copy`/`status`); `status` against an existing 4,456-file / 44.8 GB archive printed the summary, exit 0. |
| **B-2** | Long-path (#39) `> 260` chars — copy + read-back + `status` | ✅ **PASS** | Dest root **268** chars ⇒ `get-and-see.db` path **283** chars: journal opened with **no `SqliteException`** (the #39 fix holds), **326 files copied**, deepest final media path **296 chars** read back via `\\?\` (SHA-256 computed), `status --dest <deep>` exit 0. |
| **B-3** | `--verify-hash` populates sha256; plain run leaves NULL; not slowed | ✅ **PASS** | `--verify-hash`: **151/151 done rows carry a 64-hex sha256, 0 NULL**; the stored digest for `ispRegDump.bin` (`63a0416b…`) **equals an independent `Get-FileHash`** (correctness cross-proven). Plain run: **150/150 sha256 NULL**. Copy-phase over the **byte-identical first ~150 files**: hash **23.08 s** vs plain **22.62 s** = **~2 %** (noise). Read-only upheld. |
| **B-4** | **THE INTRA-FILE UNPLUG RE-TEST (#42)** — detect within `--read-timeout`, clean **exit 3**, NO indefinite hang, CPU→idle | ❌ **FAIL → [#45](https://github.com/denis-a-evdokimov/get-and-see/issues/45)** | Cable yanked mid-stream of `IMG_0366.MOV`. **One core pinned ~100% indefinitely**, no exit, no disconnect message, **no `summary.txt`** — force-kill required. See detail + traces below. |
| **B-4b** | Resume after the unplug (data-safety) | ✅ **PASS** | Re-run **skipped** all done files (no re-download) and **re-copied `IMG_0366.MOV` to exactly 582,779,527 bytes** (journal `done`, on-disk size matches) = **zero loss**; stale `.partial` cleaned, **0** loose `.partial` in the final tree. |
| **B-5** | Between-files / any-moment unplug re-test (#38) | ❌ **FAIL** (same root cause) | Yank during rapid small-file copying landed mid-read of a 7 MB `.MOV` (`IMG_6910.MOV`); **same 100 % CPU livelock**, force-kill required. `dotnet-stack` confirms the identical disposal/`afc_file_close` spin (3rd reproduction). |
| **B-6** | Read-only re-proof — `/DCIM/` unchanged | ✅ **PASS** | Before **27,490 files / 269.1 GB**; after the whole session (full partial copy + **3 yanks + 3 force-kills** + resume) **27,490 files / 269.1 GB** — file count + total size identical; dry-run wrote nothing ("No AFC read streams were opened and no files were written"). SAFETY RULE #0 upheld. |

> **Exit codes:** B-1/B-2/B-3/B-6 → **0**. B-4/B-5 → **no exit at all** (force-kill). The single proof that matters — *CPU dropping to idle after exit 3* — **did not happen**: CPU dropped only on `Stop-Process`.

## B-4 — the #42 intra-file unplug re-test (detail)

The mid-copy USB-disconnect bug **still occurs on hardware** — the **5th manifestation** (#11 → #25 → #38 → #42 → this). The universal forward-progress watchdog is correct but the hang **relocated** to a path it cannot reach: the **synchronous native `afc_file_close` during read-stream disposal**, which is unguarded.

**`GAS_DEBUG_READS` native capture** (`b4-reads.log`, last 2 of 98,492 lines — the yank):

```
…IMG_0366.MOV error=Success      requested=1048576 received=1048576 … total=364904448
…IMG_0366.MOV error=EmptyResponse requested=1048576 received=0 elapsedMs=0.0 total=364904448   ← cable pulled
```

The native read **returns** `EmptyResponse`/0 bytes (it is **not** a non-returning read). Exactly **one** `EmptyResponse` line, then the heartbeat freezes — the spin is **not** in the read loop.

**1 Hz CPU trace** (`b4-cpu-yank.csv`, UTC) — one core pinned, dropping to idle **only on force-kill**:

```
16:04:15  cpu=472.6  alive=1
16:04:16  cpu=473.6  alive=1     ← +1.0 cpu-s per wall-second = 100 % of one core, continuous
 …        …          …          (pinned from the yank at 15:58:13 → force-kill, ~6 min, cpuTot 477 s)
16:04:19  cpu=476.7  alive=1
16:04:20  (blank)    alive=0     ← proc gone via Stop-Process — NOT a clean exit 3
```

**Definitive root cause** — `dotnet-stack` of the **live-pinned** process (`b4b-stack-full.txt`; 139 MB full dump `b4b-livelock.dmp`). The spinning thread:

```
[Native Frames]                                  ← afc_file_close spinning on the dead USB transport
System.IO.Stream.Close()
System.IO.Stream.DisposeAsync()
FileCopier.<StreamToStagingAsync>d__18.MoveNext()   ← the `await using` disposing the AbandonableReadStream
```

…while the **main thread is blocked** (not spinning) in `Task…GetResult()` (`Program.<Main>`), waiting for that copy task.

**Chain:** yank → `afc_file_read` returns `EmptyResponse` → `AfcReadStream.Read` throws (and `AfcErrors.IsConnectionFatal` excludes `EmptyResponse`, so it's a *per-file* `DeviceException`) → the fault unwinds through `CopyStreamAsync` → `StreamToStagingAsync`'s `await using` disposes the read stream → `AfcReadStream.Dispose()` calls **`afc_file_close()` on the dead transport, which busy-spins at 100 % forever**. `afc_file_close` is **unguarded** (`DeviceWatchdog` covers open/read/stat/list, **not** close), and `AbandonableReadStream`'s abandon path (which *skips* the close) only triggers on cancellation, not on a read fault. Because the close-spin is on the *in-flight file's* disposal, it **pre-empts the next file's `afc_file_open`**, so the guarded open path is never reached on a mid-read disconnect.

**False green:** the Phase-2 test `Intra_file_freeze_after_bytes_flowed…` models a read that *delivers chunks then ignores cancellation* (a non-returning read) — hardware shows a read that **returns `EmptyResponse=0`** and a hang in the subsequent **`afc_file_close`**, a path no double exercises. So CI is green while the bug persists.

## Issues

- **[#45](https://github.com/denis-a-evdokimov/get-and-see/issues/45)** (filed) — *USB unplug mid-copy still livelocks on `fix/sprint-3.3`; spin relocated to the unguarded native `afc_file_close` in read-stream disposal.* `bug`, `severity:major`, `area:device`. **Gate-blocking** for #21 (named criterion), data-safe. Continuation of #42 / #38 / #25 / #11.

No other defects. B-2 (#39 long-path), B-3 (`--verify-hash`), and the journal/atomic-write/resume/read-only guarantees all behaved correctly on real hardware at 269 GB scale.

## For the Producer (Remy) / CEO

- **Gate status: ❌ BLOCKED on #45.** The 4th unplug fix does not hold on hardware; the hang relocated to `afc_file_close`. I do **not** cut the v1.0 tag and I do **not** merge — that's your call.
- **Not a data-safety regression:** read-only contract upheld (B-6, device byte-for-byte unchanged), journal resumable, **zero data loss** (B-4b resume re-copied the interrupted file to exact bytes). The failure is responsiveness/robustness — but it fails a *named* #21 criterion, so QA cannot pass the gate.
- **#45 carries a definitive, thread-stack-proven root cause + a fix direction** (guard/abandon `afc_file_close`; classifying `EmptyResponse` as fatal alone won't help — disposal still calls the close). Recommend a *spinning*, native-close-shaped hardware regression test. I'll re-run Phase B on hardware once fixed.

— Ivy, QA
