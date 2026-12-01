# Authoring with an AI assistant

Two working patterns cover authoring archetypes and instances with an AI
assistant. They differ in who drives and where the files live. Validation is
the shared quality gate in both: the [same API](validating) checks the work
at each step.

## Automated work: the agent writes the files

The agent is the author. It writes complete archetype and instance JSONs as
plain files in an outside folder, runs the validation loop itself, iterates
until both pass, and hands over finished artifacts for the human to review
and import into Spondere.

The loop:

1. Write the archetype. Validate it through `POST /validation/archetype`.
2. Read the config surface from the passing response: it names every key an
   instance may set.
3. Write the instance, with profile keys taken from that surface.
4. Validate the pair through the bundle form of
   `POST /validation/instance`.
5. Fix what validation reports and repeat until the response carries
   resolved config - the proof the pair works.

The human's role is approval, not editing: review the artifacts, import
them, work from there. This is the batch pattern - one task in, a working
pair out. It needs the format pages, the catalogs, the validation API, and
the [worked example](examples/chat-example) to imitate.

Choose this pattern when authoring from scratch, when no editor session is
running, or when the artifact matters more than the session - the files are
portable and readable without Spondere.

## Assisted work: the human drives in the editor

The human is the author, working visually on the pair inside Spondere's
editor: the imported archetype's canvas and the instance's config page. The
agent is the collaborator pointed at the **stored entity files** - the
archetype and instance as Spondere holds them on disk.

The loop:

1. The human edits in the UI: adds a node, repoints a model, changes a
   prompt.
2. The agent reads the stored pair and validates it by id, through
   `GET /validation/archetype/{id}` and `GET /validation/instance/{id}`.
3. The agent reads the issues and reports what is wrong, by check name,
   against the rules pages.
4. The human or the agent fixes the stored files; validation by id confirms
   the current state directly - no file copying, always exactly what the
   editor holds.

This is the interactive pattern - human intent, agent execution, shared
checking loop. Choose it when the visual view matters: the human sees the
graph shape and config page live, and the agent contributes structure,
values, and checking.

Editing the stored files updates what the editor shows; the pair of
validate-by-id routes exists precisely so the assistant checks the same
state the user is looking at.

## What both patterns share

- The same validation API, the same issue vocabulary, the same finish
  line: a response that carries resolved config.
- The same doc set: formats and catalogs say what the files mean, the rules
  pages say when a validator issue fires, and the worked example shows the
  whole shape.
- The same division at the end: the run belongs to Spondere, the files to
  the author, the checking to the API.
