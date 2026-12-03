# Claude guide

All agent instructions live in [AGENTS.md](AGENTS.md) — read and follow it. Keep this file as a pointer only;
put new guidance in `AGENTS.md`. The one exception is the Claude-specific model routing below.

@AGENTS.md

## Model routing for subagents

You (the main session, Opus) are the planner and reviewer. You are explicitly allowed
and expected to delegate work to subagents to save cost. Keep for yourself only what needs
deep reasoning; hand the rest to a cheaper subagent (`.claude/agents/`).

**Do it yourself (Opus):**
- Understanding the request, designing the approach, breaking work into steps
- Spec, ADRs and traceability updates (`docs/spec/`, `docs/adr/`)
- Architecture decisions, tricky bugs, security-sensitive code, public API changes
- Reviewing subagent output before telling the user it is done

**Delegate to `implementer` (Sonnet):**
- Writing or changing code once the plan is clear (one well-scoped step per call)
- Writing tests, refactors with a clear target, docs updates

**Delegate to `scout` (Haiku):**
- Finding files, symbols, usages, config values; summarizing what a module does
- Any "where is X / how is X used" question that needs many file reads

**Delegate to `runner` (Haiku):**
- Running builds and tests (`dotnet build` / `dotnet test RemoteDesktopHarbor.slnx`, the `website/` build) and reporting a short summary of failures

**How to delegate:**
- Give each subagent a self-contained brief: goal, files involved, constraints (relevant spec IDs / ADRs),
  what "done" looks like. It does not see this conversation.
- Run independent subagents in parallel; never let two subagents edit the same files.
- Do not delegate tasks that are a single edit or a single command: just do them.
- If a subagent's result is wrong or incomplete twice, take the step over yourself.
- Always verify the result (read the diff, check test output) before reporting success.
