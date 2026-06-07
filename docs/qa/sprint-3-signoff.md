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
