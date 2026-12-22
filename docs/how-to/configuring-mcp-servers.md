# Configure MCP servers

MCP (Model Context Protocol) is a standard way for tools to expose themselves
to AI applications. When you connect an MCP server to Spondere, the tools it
offers become available to your agents, gated like every other tool.

This page shows you how to add a server, sign in to it if it requires it, and
register its tools. It assumes you have Spondere running and an admin account.

## Where MCP servers live

Open the **MCP** view (the Plug icon) from the left icon bar. It opens on the
**MCP Servers** surface. Each server is a card. Use **Add Server** to create one.

A server card holds everything for one server. How to reach it, how to sign
in (if it needs it), and the tools it offers.

## Two kinds of servers

Spondere connects to MCP servers in one of two ways. The provider's own
documentation tells you which kind you have.

| Kind | What it is | What you provide |
|---|---|---|
| **Stdio** | Spondere launches the server program on this machine and talks to it over its standard input and output | The command that starts it, as a JSON startup config |
| **HTTP** | The server runs somewhere else (often run by the provider) and Spondere connects to it over HTTPS | The server URL, plus OAuth client credentials if the provider requires sign-in |

If a provider tells you to run `npx` or `uvx` with a package name, that is a
Stdio server. If a provider gives you a URL like `https://...`, that is an
HTTP server.

## Add a Stdio server

1. Open the **MCP** view from the left icon bar, then select **Add Server**.
2. Give it a name.
3. Set **Transport** to **Stdio**.
4. Paste the startup config into **Startup Config**. It is JSON with three
   fields:

   ```json
   {
     "command": "npx",
     "args": ["-y", "@example/mcp-server"],
     "env": { "API_KEY": "your-key-here" }
   }
   ```

   - `command` is the program to run. It must be installed and on your PATH.
   - `args` is the list of arguments passed to it.
   - `env` is optional. Use it for keys the server needs.

5. Select **Save**.
6. Select the start button on the card. The badge reads **Running** when the
   server is up.

## Add an HTTP server

1. Open the **MCP** view from the left icon bar, then select **Add Server**.
2. Give it a name.
3. Set **Transport** to **HTTP**.
4. Paste the server URL into **Server URL**. It must be an `https://` URL.
   Plain `http` is only accepted for servers on this machine (localhost).
5. If the provider requires sign-in, create OAuth credentials with the
   provider first (see [Google servers](#google-servers) below), then enter
   the **Client ID** and **Client Secret**, and select **Save**.
   If the server does not require sign-in, leave both blank and select
   **Save**.
6. If the server requires sign-in, select **Authorize** on the card. Your
   browser opens the provider's sign-in page. Sign in and approve access. The
   tab that opens afterwards says the authorization is complete. Close it.
   The card then shows an **Authorized** badge.
7. Select the start button on the card. The badge reads **Running** when the
   server is up.

Changing the client ID or client secret drops the stored sign-in. After you
change either one, select **Authorize** again.

## Google servers

Google's MCP servers (Gmail, Calendar, Drive, and others) require OAuth. The
quickest way to get a client for personal use is Google's personal-mode
onboarding.

::: warning Personal use only
Personal mode creates a project and client tied to your own Google account
with no verification. It is a quick start for your own use, not a setup for
apps you ship to other people. If you need other users to sign in, you need a
verified app in a Google Cloud project instead.
:::

1. Go to [Google Auth Platform](https://console.cloud.google.com/auth/overview/personal)
   and choose the personal-use option. It creates a project and an OAuth
   client for your own Google account in one step, with no consent-screen
   setup and no verification.
2. Copy the **Client ID** and **Client Secret** it gives you. The secret is
   shown only once, so store it somewhere safe.
3. In the Cloud Console, enable the API and the MCP service for the Google
   service you want. For example the Gmail API and the Gmail MCP service.
4. In Spondere, paste the client ID and secret into the server card, select
   **Save**, then **Authorize**.

Things to know:

- Google only returns a refresh token on the first consent. If you
  re-authorize, Spondere keeps the existing refresh token rather than
  dropping it.
- Google's hosted MCP endpoints expect the OAuth client to be marked as an
  AI-powered agent. In **Google Auth Platform → Clients**, tick **Use this
  client for an AI-powered agent**, or the MCP server rejects requests.
  Google documents this flag for Web application clients with a fixed
  callback. Whether a Desktop app client is accepted by the hosted endpoints
  is not documented. If the flow fails, this is the first thing to check.
- Gmail additionally requires membership in the Google Workspace Developer
  Preview Program.

## Discovering and registering tools

Connecting a server does not give your agents its tools yet. You choose which
tools to register, and you tell Spondere how each parameter maps to the
policy gate.

1. On the server card, expand **Discovered Tools** and select **Discover**.
   Spondere starts the server if it is not running and asks it what it
   offers.
2. Each discovered tool appears with its parameters. For each tool you want
   available, set a mapping for the parameters that carry file paths:
   - Set **Resource** to **Path**.
   - Set **Action** to **read** or **write**.
   - Leave the rest as **Unmapped**. Unmapped parameters are not checked
     against the file access rules.
3. Select **Save Tool** for a new tool, or **Save Mappings** for one you have
   already saved.

Only saved tools are registered with the gate. If a server reports a tool you
have not saved, it does not exist as far as your agents are concerned. If a
tool disappears from the server, a warning appears on the card. If a new tool
appears, a warning tells you to discover and save it.

The path mapping is what ties an MCP tool into the same file access rules the
built-in file tools use. A parameter mapped to **Path** with action **write**
is checked against the project's write rules before the call goes through, and
the same for **read**. Without a mapping, the gate has nothing to check and
the parameter passes through unchecked. See [Set up a project](/using/projects)
for the file access rules themselves.

Once tools are registered, control which instances and streams may call them
in [Set up tools on an instance](/using/instance-tools).

## Day to day

- **Auto Start** on the card starts the server automatically when the client
  starts. Turn it off for servers you rarely use.
- The **start/stop** button toggles the server. Stopping unregisters its
  tools.
- **Delete** removes the server and its tool definitions. It also removes the
  stored credentials.
- **Revoke** (shown when authorized) removes the stored sign-in tokens but
  keeps the client ID and secret, so you can re-authorize without re-entering
  them.
- Disabled servers stay in the list but are skipped at startup.

## If something does not work

| Symptom | What to check |
|---|---|
| Server fails to start (Stdio) | The `command` is installed and on PATH. The JSON is valid (quotes, commas, braces). The `args` are correct |
| Server fails to connect (HTTP) | The URL is correct and reachable. It uses `https` (or localhost). The server is actually running |
| **Authorize** button is missing | Save the client ID and secret first. The button appears once both are stored |
| Card shows **Expired** | Select **Authorize** again |
| Tools do not appear in agents | Select **Discover**, then **Save Tool** for each tool you want. Unsaved tools are not registered |
| A tool call fails at run time | Check the run's event stream. The gate may have refused the action because of an unmapped or denied parameter, or the tool is denied in the instance's tool policy |
