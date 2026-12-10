---
name: decision
description: Records an important project decision in DECISIONS.md. Use when the user says "record the decision", "zapíš rozhodnutie" or "/decision", or when a conversation produced a decision worth keeping (choice of approach, rejected alternative, new rule, anything about licensing or game content).
---

# Recording a decision in DECISIONS.md

## What to record

Decisions that **cannot be read from the code** and that someone will ask about in six months:
a choice of approach, a rejected alternative and why, a new binding rule, a change of
direction, anything that affects licensing or what is published. Do not record bug fixes,
ordinary implementation details or what the git history already shows.

## Steps

1. **Get the content clear.** From the conversation, or with a question if something is
   missing, establish:
   - what was decided (one sentence),
   - why (the motivation, the problem it solves),
   - which alternatives were considered and why they lost (if any),
   - the rules or follow-ups that come out of it.
2. **Take the next free number** `D-NNN` (last used + 1; numbers are never reused).
3. **Pick the section** in `DECISIONS.md` (Licensing and game content / Audio and haptics) and
   add the entry **at the end of it**. If none fits, start a new section at the end of the file.
4. **Write the entry** from the template below. English, compact: 5 to 12 lines, no essays.
   The date is the day the decision was made (YYYY-MM-DD), normally today.
5. **If the new decision replaces or changes an old one:** set the old entry's status to
   `superseded by D-NNN` (never delete or rewrite the old entry) and mention it in the new one.
6. If the decision changes a rule summarized in `CLAUDE.md` ("Hard rules for the agent" or
   "Architecture in short"), or what `README.md` or `THIRD_PARTY_NOTICES.md` say, update those
   in the same change.
7. Show the finished entry to the user in the reply. Do not commit; Miro asks for commits.

## Entry template

```markdown
### D-NNN: Short, telling title
**Date:** YYYY-MM-DD · **Status:** active

**Decision:** What was decided, one or two sentences.
**Why:** The motivation, the problem it solves.
**Rejected alternatives:** What was considered and why not. (leave out if none)
**Consequences:** Rules or follow-ups that come out of it. (leave out if none)
```

## Style

- Write for a reader six months from now: do not assume the context of today's conversation.
- The repository is public: no private details, no names other than Miro's, no secrets.
- Point to files (`Assets/Scripts/...`) where it helps.
- Link related decisions by number ("see D-001").
- Say who decided when it matters ("Miro accepts that risk"), and mark what is a guess.
