# Connect a model

In order to use any agent, you first need to define a provider endpoint and a model.

The chain has four links, and each depends on the one before it:

1. An endpoint entry: the address of a provider and the protocol it speaks.
2. A credential attached to that entry: the API key. (if needed)
3. A model entry: the provider's model name, plus the endpoint that serves it.
4. A model selected on the instance configuration page.

Work top to bottom. Skipping ahead produces an instance that looks configured and
fails when you run it.

## Choose a scope first

Every pool has a scope, and the scope is a real choice. It decides which program
sends the request and which machine holds the API key.

|                                      | Local scope                                   | Server scope                                |
| ------------------------------------ | --------------------------------------------- | ------------------------------------------- |
| Which program dispatches the request | The client, on your machine                   | The server                                  |
| Where the API key is stored          | On this machine, in the client's secret store | On the server, in the server's secret store |
| Which instances can use the pool     | Any instance on this machine                  | Any instance served by that server          |

Pick **Local** when the request should leave from your own machine, which is the
usual case when you run a model locally with Ollama, LM Studio or
llama.cpp-server. Pick **Server** when the key should live on the server, for
example when one provider account is shared.

A model entry and the endpoint entry it names must be in the same scope. Decide
before you create anything, because a cross-scope pair fails when the run tries
to resolve it, not when you save it.

## Create the endpoint pool

1. Select **Pools** in the left icon bar.
2. Click the + next to the Endpoints pools card.
3. Choose a **Scope**, either Local or Server.
4. Type a **Name**, then select **Create**.

The form closes and the new pool appears in the left column under its type
heading, with a scope tag and a count of 0.

Pools are grouped by the type they hold, so your endpoint pool appears under the
endpoint heading. You can rename a pool later by double-clicking its name;
renaming changes the label only, and everything pointing at it keeps working.

![endpoint pool](../images/create-endpoint.png)

## Add an endpoint entry

With the pool selected, select **New entry** in the right-hand header.

1. Type an **Entry id**. This is a short handle you will refer to, not an address.
2. Type a **Display name**. This is what you and the pickers will read.
3. Type a **Base URL**. This is the address requests go to.
4. Choose an **Adapter**.
5. Select **Add entry**.

The form closes and the entry appears as a row, showing its display name and its
id in separate columns. Click the row to expand it, and you will see the same fields in addition to a new credential field.

Two things about these fields:

- The base URL does not need a scheme. An address on this machine is completed
  with `http://`, and anything else with `https://`. The address is rewritten
  when you save, so what is stored is what requests actually use.
- A plaintext `http://` address is refused unless it stays on this machine. The
  API key travels in a request header and your prompt travels in the body, so
  Spondere will not send either to a routable host in the clear.

The **Adapter** list offers exactly the adapters the running client has
registered. Today there is one, `openai`, which covers every
OpenAI-compatible endpoint, including local servers. If the list is empty, the
client registered none and no endpoint entry can be completed.

## Add the credential

The credential is deliberately not part of the entry. It is stored separately,
keyed by the entry id, and the interface never sends its value back to the
browser. The screen can only tell you whether one exists.

1. Click the saved endpoint entry's row to expand it.
2. Find the **Credential** field. While nothing is stored it reads "No credential.
   The endpoint dispatches unauthenticated."
3. Type the key into the **API key** box and select **Save**.

* If Ollama is installed on your machine, and you are logged in, you can point the endpoint directly to the Ollama endpoint without providing the API key.

The line changes to "A credential is stored for this endpoint.", the box empties,
its placeholder becomes "Replace credential", and a **Clear** button appears.

The entry must be saved before a credential can be attached, because the entry id
is the key the credential is filed under. That is why the Credential field only
appears on an entry that already exists.

If your local inference server needs no key, you can leave this empty. The
endpoint will dispatch unauthenticated, which is what the line above the field
tells you.

## Create the model pool

![create-model](../images/create-model.png)

1. Select **New pool** again.
2. Choose the model type.
3. Choose the same **Scope** you chose for the endpoint.
4. Type a **Name**, then select **Create**.

A second pool appears under the model type heading.

## Add a model entry

1. Select your model pool in the left column.
2. Select **New entry**.
3. Type an **Entry id** for the model binding.
4. Type a **Display name**.
5. Type the **Provider model id**. This is the exact name the provider expects,
   not a label of your own. For a local Ollama server this is the model as Ollama
   knows it, for example `llama3:latest`.
6. Choose an **Endpoint**. The picker lists entries grouped by pool, each group
   labelled with the pool name and its scope.
7. Select **Add entry**.

The model entry appears in the pool. Expanded, it shows the endpoint you picked.

A model entry names exactly one endpoint entry. A provider model name belongs to
one provider, so the pairing is part of the entry rather than something each
graph sets.

The endpoint picker lists entries from every pool of that type, including the
other scope. Pick one in the same scope as the model entry. If you pick across
scopes, the entry saves and then fails when the run resolves it.

## Select the model on the instance

![instances](../images/instances.png)

1. Open the instance's configuration page. From the roster clicking the gear icon
   on the instance row. or the sidebar on in the instances viewport.
2. Find the model field. On the shipped example every field sits in a **Default**
   group, because that graph does not define a page layout of its own.
3. Open the model picker and choose the model entry you created.
4. Select **Save** in the page header.

![instance-config](../images/instance-config.png)

The unsaved dot on the tab clears, and the instance now dispatches with that model.

The value stored is a reference to the entry, not a copy of its address. Change
the endpoint's address later and every instance using it follows.

## When it does not work

These are the messages the interface actually shows, so you can match what you
see to a cause.

| What you see                                                            | What it means                                                            | What to do                                                                |
| ----------------------------------------------------------------------- | ------------------------------------------------------------------------ | ------------------------------------------------------------------------- |
| "Model entry ... names no endpoint"                                     | The model entry's Endpoint field is empty.                               | Expand the model entry and pick an endpoint.                              |
| "Model entry ... names endpoint ..., which does not resolve"            | The endpoint id in the model entry is not in that scope's endpoint pool. | Check the endpoint entry still exists, and that you picked the right one. |
| The model picker offers an endpoint, but the run still fails to resolve | The model and the endpoint are in pools of different scopes.             | Recreate the model entry against an endpoint in the same scope.           |
| "Endpoint entry ... has no base URL"                                    | The endpoint entry was saved without one.                                | Expand the entry and fill in the base URL.                                |
| "Endpoint entry ... names no adapter"                                   | The endpoint entry was saved without an adapter.                         | Expand the entry and choose one.                                          |
| Requests fail with an authentication error                              | The endpoint has no stored credential.                                   | Expand the endpoint entry and save an API key.                            |
| The adapter list is empty                                               | The running client registered no adapter.                                | Check the client terminal started cleanly.                                |
| The entry will not save and the message names the base URL              | The address is not a URL, or it is plaintext and not on this machine.    | Use `https://`, or point the entry at a local server.                     |

## Next

Once a model resolves, see [Getting around the interface](../using/interface-tour) for the window.
