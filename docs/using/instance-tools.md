# Set up tools on an instance

Spondere ships with built-in tools for working with files, and it can connect
to MCP servers that can add more tools. This page covers the tool policy: which tools an instance may call, what they may do, and how many times per run.

The tool policy lives on the instance's config page.

You can open it from the roster: select the gear icon on the instance row, then expand **Tool Policy**.

## What you see

The section lists every tool registered with the client, grouped by category.
Each built-in tool is in the **Filesystem** category. Tools from an MCP
server use the server's name as their category.

Each row shows the tool's name, its description, and three controls:

- **Tool Access**: what the tool may do.
  - **Deny** blocks the tool entirely. It is invisible to the instance, the gate refuses every call if the agent calls it.
  - **HITL** holds each call for your approval before it runs.
  - **Allow** lets the call through, subject to the budget and resource policies.
- **Budget**: an optional per-run call limit for this tool. When set, it
  overrides the total budget only for this tool.
- **Limit Rule**: what happens when the budget runs out.
  - **Deny** blocks the call that would exceed the budget.
  - **HITL** asks for your approval instead.
  - **End run** stops the run.

At the top of the section is a **Total budget** row. It caps tool calls per
run across every tool that does not have its own budget. Each tool with its
own budget draws from its own budget instead.

The count next to the section title shows how many tools are not denied.

## Set the policy

![open-instance](../images/instances.png)

1. Open the instance's config page and expand **Tool Policy**.
2. Set **Tool Access** for each tool. Start from Deny for anything the agent
   does not need, and open up from there.
3. Optionally set a total budget, and per-tool budgets for tools you want to
   cap separately.
4. Select **Save** in the page header. Tool policy changes save with the
   rest of the page.

![tools-policy](../images/tools-policy.png)

The gate enforces the policy on every call. A denied tool is refused before
it runs, and the refusal is recorded in the event stream.

## Streams can narrow the policy

A stream can further restrict the instance's policy, never widen it. Open a
stream, open its config pane, and expand **Tool Policy** there. The rules you
set on the stream apply to that stream only, and only to tools the instance
already allows. A stream cannot allow a tool the instance denies.

Stream overrides can also be reverted per tool, and the budget override can
be reverted to the instance's budget.

## How this fits with file access

Tool access is one of two gates a file operation passes through. The other is
the project's file access rules, which govern which paths a tool may touch.
A tool can be allowed in the tool policy and still be refused by the file
access rules. See [Set up a project](/using/projects) for the file side.

MCP tools that carry a **Path** parameter participate in the same file access rules, but only if the parameter is mapped. See [Configure MCP
servers](/how-to/configuring-mcp-servers) for how to map a parameter.

## Built-in tools

Spondere ships these file tools. They appear in the tool policy like any
other tool.

| Tool              | What it does                             |
| ----------------- | ---------------------------------------- |
| Read text file    | Reads a file, with optional line numbers |
| Write text file   | Writes or overwrites a file              |
| Copy file         | Copies a file                            |
| Move file         | Moves or renames a file                  |
| Create directory  | Creates a directory                      |
| List path         | Lists a directory                        |
| Search filesystem | Finds files by name or pattern           |
| Search text       | Searches file contents                   |
| Delete file       | Deletes a file                           |

All of them are subject to the project's file access rules and to the tool
policy on the instance.
