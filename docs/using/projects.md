# Set up a project

A project groups the work you are doing: the streams that belong together, and
the files those streams are allowed to touch. This page covers creating a
project and setting its file access rules.

## Create a project

![create-project](../images/create-project.png)

1. Open the **Projects** panel from the left icon bar.
2. Select the **plus** button in the panel header.
3. Type a name and confirm.

The first project is created for you when you sign up and is pinned to the top
of the panel with a **default** marker. Other projects are listed and ordered by name. Select a project row to expand it and see the Instances and streams associated with it.

Click the gear icon on a project row to open the project's page.

The page holds the project's name, its archive action, its file access rules, and its
streams. you can double-click the name to rename it.

![open-project](../images/open-project.png)

## File access

Every project carries a set of file access rules. They decide which paths the
agents in this project may read and which they may write. A path with no rule
is refused.

The rules live on the project's page, in the **File Access** section. They
apply to every stream in the project.

### Add a root path

![add-path](../images/set-paths.png)

1. On the project's page, expand **File Access**.
2. Select **Add Root Path**.
3. Pick a folder in the picker. You can choose whether the rule covers its
   subfolders.
4. The new rule is written with read and write set to **Allow**. Tighten it
   from there if you want something narrower.

### Edit the rules

![set-path-rules](../images/paths-rules.png)

- Select a cell to change its level. Setting a cell on a row with no rule
  creates one.
- Tick **sub** to extend a rule to the whole subtree.
- Clear a row to drop its rule and go back to inherited.
- If you deny a folder that has more permissive rules under it, Spondere asks
  whether to clear those rules too, so the denial is not silently undercut.

Write implies read. Setting write to a level pulls read up to match if read
was lower, and lowering read below write pulls write down with it. You cannot
end up with a write allow over a read deny.

One behavior worth knowing: setting **read** on a deep folder also raises
read on the folders above it that already carry a rule, so allowing a deep
folder is not blocked by a stricter rule sitting on one of its parents.

### How this reaches the agents

File tools and MCP tools with a **Path** parameter are checked against these
rules before they run. The gate reads the project the stream belongs to. A
call to a path with no covering rule is refused, and the refusal is recorded
in the event stream.

## Archive a project

Select **Archive** on the project's page. The project's streams and their
event tapes move to the archive folder. Nothing is deleted. Archiving is
refused while any of the project's streams are running.

#
