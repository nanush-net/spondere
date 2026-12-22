# Getting around the interface

The window has four fixed parts: a bar across the top, a narrow icon bar down the
left, a centre area of tabs, and a status bar along the bottom. A side panel sits
between the icon bar and the tabs, showing either the roster or the projects
pane.

![stream](../images/stream-viewport.png)

## The left icon bar

Every icon is a destination. Selecting one opens that surface as a tab in the
centre, and the icon stays lit while that tab is selected. The light comes from
the tab rather than from the click, so an icon also lights up when you arrive at
that surface by another route.

From top to bottom:

| Icon | Tooltip | What it opens |
|---|---|---|
| ![users](/icons/users.svg){.icon} | **Roster** | Opens and closes the roster panel at the left edge. A panel, not a tab. |
| ![folder-kanban](/icons/folder-kanban.svg){.icon} | **Projects** | Opens and closes the projects panel, in place of the roster. A panel, not a tab. |
| ![workflow](/icons/workflow.svg){.icon} | **Archetypes** | The archetype list, where graphs are defined. |
| ![layers](/icons/layers.svg){.icon} | **Instances** | The instance list, where a graph is given a configuration and run. |
| ![boxes](/icons/boxes.svg){.icon} | **Pools** | The pools surface, where endpoints and models are described. |
| ![plug](/icons/plug.svg){.icon} | **MCP** | The MCP Servers surface, where you register external tool servers. |
| ![shield-user](/icons/shield-user.svg){.icon} | **Admin** | The admin view. |

The roster and the projects panel are two tabs in the same left border. The
roster icon shows the roster and hides the projects panel; the projects icon
does the reverse. They are never both visible at once. Each stays lit while
its panel is showing. The other icons open a surface as a tab in the centre.
Selecting an icon for a surface that is already open selects that tab rather
than opening a second copy. Each surface keeps one tab for as long as it is open.

At the bottom of the bar is a circle with initials. It is a placeholder for
account settings and does not open anything yet.

The **MCP** view holds the **MCP Servers** surface, where you register external
tool servers. See [Configure MCP servers](/how-to/configuring-mcp-servers).
Model providers and endpoints live in **Pools**. The **Admin** view is
currently empty.

## The roster panel

The roster is your working set. It lists every instance that has been promoted to
it, with that instance's streams underneath.

Each instance row has, from left to right:

- A caret. Select it, or select the instance name, to expand or collapse the
  stream list.
- A status dot. It does not reflect the instance's state yet.
- The instance name. An instance with no name shows as **Unnamed instance**.
- A plus icon, tooltip **New stream**. It asks for a stream name and creates the
  stream on that instance.
- A gear icon, tooltip **Instance settings**. It opens the configuration page for
  that instance.

Expanding a row shows one row per stream. Selecting a stream row opens it in a
tab in the centre.

## The projects panel

The projects panel is the project-first view of the same objects the roster
shows. The roster answers "what is running"; the projects panel answers "what
does this project hold". It takes the place of the roster in the side panel -
the two are never visible at once.

The panel lists your projects. The first project is the one created at sign-up
and is pinned to the top with a **default** marker; the rest follow in name
order. A **plus** button in the header creates a project.

Each project row shows the project name, a **default** marker on the pinned
project, and a count of the streams it holds. Select the row to expand it. It
opens onto the instances those streams run on, grouped by instance, and each
instance row expands again onto its streams. An instance appears here only
through a stream in this project; an instance with no stream here is not
listed.

Each instance row shows a status badge (**Idle**, **Running**, or **Held**), a
plus icon to create a stream on that instance in this project, and a gear icon
for that instance's settings. A folder icon on the project row opens the
project's own page.

The project page opens as a tab titled with the project name. It holds the
project's standing data: its name (double-click to rename), an archive
action, a file-access section, and a streams section. Archiving moves the
project's streams and their event tapes to the archive folder; it refuses
while a stream is running.

## The centre: tabs

Every surface you open becomes a tab in the centre area. Select a tab to bring it
forward, drag it to rearrange, and close it with its close control.

The tab titles you will see:

| Icon | Title | What it is |
|---|---|---|
| ![cassette-tape](/icons/cassette-tape.svg){.icon} | The stream's name | One session of one instance - see [Inside a stream tab](#inside-a-stream-tab-the-viewport) |
| ![sliders-horizontal](/icons/sliders-horizontal.svg){.icon} | **Config:** and the instance name | That instance's settings |
| ![plug](/icons/plug.svg){.icon} | **MCP** | The MCP Servers surface |
| ![shield-user](/icons/shield-user.svg){.icon} | **Admin** | The admin view |
| ![workflow](/icons/workflow.svg){.icon} | **Archetypes** | The archetype list |
| ![layers](/icons/layers.svg){.icon} | **Instances** | The instance list |
| ![boxes](/icons/boxes.svg){.icon} | **Pools** | The pools surface |
| ![workflow](/icons/workflow.svg){.icon} | The archetype's name | The archetype editor |
| ![folder-kanban](/icons/folder-kanban.svg){.icon} | The project's name | The project page |

Two kinds of tab carry a state marker. An instance config tab and an archetype
editor tab each show a dot when they have unsaved changes. The dot clears when
you save.

Middle-clicking a tab closes it, the same as its close control. Closing a tab
with unsaved changes asks before discarding them.

## Inside a stream tab: the viewport

A stream tab is not a chat window. It is one session of one instance, and it
holds everything that session needs in one dockable layout: the projections the
archetype declares, a live view of the graph, and the stream's own
configuration.

Across the top of the tab is a header. It shows the stream's name (editable in
place), the instance it runs on, the project it belongs to, a config-issue
badge when the stream's effective profile is invalid, a runtime power toggle
(lit when the stream has a live runtime), and a status pill (**Running**,
**Idle**, or **Held**). Releasing a runtime mid-run asks first.

Below the header is the viewport: a set of panes arranged as tabs and splits,
like a small window manager inside the tab. You drag a pane's tab to rearrange
the layout, and the arrangement is saved per stream. The panes are:

| Icon | Pane | What it shows |
|---|---|---|
| ![message-square](/icons/message-square.svg){.icon} | **Chat** | The chat projection, when the archetype declares one. The conversation with the instance. |
| ![list-tree](/icons/list-tree.svg){.icon} | **Events** | The event stream for the run, when the archetype declares the events projection. |
| ![layout-grid](/icons/layout-grid.svg){.icon} | **Live Graph** | The graph of the running instance, updating as nodes fire. |
| ![sliders-horizontal](/icons/sliders-horizontal.svg){.icon} | **Config Overrides** | This stream's overrides on top of the instance's configuration. |

Which projection panes exist comes from the archetype, not from the window:
an archetype that declares `chat` and `events` gives you those two panes. A
projection with no renderer yet shows a placeholder naming the projection. An
archetype that declares no projections gets no projection panes, only the live
graph and the config overrides.

Panes are fixed to the viewport - you cannot drag one into another stream's
tab, or out to the window. The arrangement is remembered per stream, so two
streams of the same instance can be laid out differently.

## The status bar

The bar along the bottom tells you what the system is doing.

| Item | What it shows |
|---|---|
| A dot and a word | Whether the browser is connected to the client. It reads **connected** when the link is up, and shows the state otherwise. |
| **Engine:** | **running** while a run is in flight, **idle** otherwise |
| A count | How many streams are active, for example "1 stream" or "3 streams" |
| A version, on the right | The application version |

If the engine reads idle when you expect otherwise, the run has finished or never
started. The message area of the chat is the place to look for why.

## Settings versus streams

These are two different tabs and it is easy to confuse them. Settings belong to
the instance and apply to all of its streams. A stream is one session of that
instance, and opening it never changes the configuration.

To change how an instance is configured:

1. Open the roster.
2. Select the gear icon on the instance row.
3. Edit the fields on the page that opens.
4. Select **Save** in its header.

A tab opens titled **Config:** followed by the instance name. It shows a
description section and a **Profile** section of settings fields, and it saves as
one unit.

To talk to an instance:

1. Open the roster and expand the instance row.
2. Select the stream you want, or select the plus icon to make a new one first.

A tab opens titled with the stream's name, showing the viewport. If the
archetype declares the chat projection, the message box is there; if it
declares only other projections, you get those instead.

## Where to go next

This is the extent of the first pass of this manual. Authoring graphs on the
canvas, installing custom nodes, and the deeper configuration model are not
covered yet.
