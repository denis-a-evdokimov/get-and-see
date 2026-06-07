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
