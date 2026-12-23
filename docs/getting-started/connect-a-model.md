# Connect a model

In order to use any agent, you first need a provider, an endpoint, and a model.

The chain has five links, and each depends on the one before it:

1. A provider entry: where requests go - the base URL - and the credential they carry.
2. An endpoint entry: which adapter serializes the request.
3. A model entry: the provider's model name, plus the provider that serves it.
4. A model selected on the instance configuration page.
5. An endpoint selected on the instance configuration page.

The endpoint is bound per graph, not by the model: the model knows its provider,
and the request builder's `endpoint` input carries the adapter binding. In the
shipped template both are instance configuration fields.

Work top to bottom. Skipping ahead produces an instance that looks configured and
fails when you run it.

## Choose a scope first

Every pool has a scope, and the scope is a real choice. It decides which program
sends the request and which machine holds the API key.

|                                      | Client scope                                  | Server scope                                |
| ------------------------------------ | --------------------------------------------- | ------------------------------------------- |
| Which program dispatches the request | The client, on your machine                   | The server                                  |
| Where the API key is stored          | On this machine, in the client's secret store | On the server, in the server's secret store |
| Which instances can use the pool     | Any instance on this machine                  | Any instance served by that server          |

Pick **Client** when the request should leave from your own machine, which is the
usual case when you run a model locally with Ollama, LM Studio or
llama.cpp-server. Pick **Server** when the key should live on the server, for
example when one provider account is shared.

The model entry and the provider entry it names must be in the same scope. The
endpoint's scope decides which host dispatches, and the credential is read from
that host's secret store, so in practice all three entries belong in the same
scope. Decide before you create anything: a cross-scope pair fails when the run
tries to resolve it, not when you save it.

## Create the provider pool

1. Select **Pools** in the left icon bar.
2. Find the **Providers** group in the left column and click the **+** on its
   header.
3. In the **New pool** dialog, choose a **Scope**, either Client or Server, and
   a **Name**. The pool type is the group you clicked + on. It is shown, not
   chosen.
4. Select **Create**.

The dialog closes and the new pool appears under the provider heading, with a
scope tag and a count of 0. Pools are grouped by the type they hold. You can
rename a pool later by double-clicking its name. Renaming changes the label
only, and everything pointing at it keeps working.

## Add a provider entry

With the pool selected, select **New entry** in the right-hand header.

1. Type an **Entry id**. This is a short handle you will refer to, not an address.
2. Type a **Display name**. This is what you and the pickers will read.
3. Type a **Base URL**. This is the address requests go to.
4. Select **Add entry**.

The form closes and the entry appears as a row, showing its display name and its
id in separate columns. Click the row to expand it, and you will see the same
fields in addition to a new credential field.

Two things about the base URL:

- The base URL does not need a scheme. An address on this machine is completed
  with `http://`, and anything else with `https://`. The address is rewritten
  when you save, so what is stored is what requests actually use.
- A plaintext `http://` address is refused unless it stays on this machine. The
  API key travels in a request header and your prompt travels in the body, so
  Spondere will not send either to a routable host in the clear.

## Add the credential

The credential is deliberately not part of the entry. It is stored separately,
keyed by the entry id, and the interface never sends its value back to the
browser. The screen can only tell you whether one exists.

1. Click the saved provider entry's row to expand it.
2. Find the **Credential** field. While nothing is stored it reads "No credential.
   The provider dispatches unauthenticated."
3. Type the key into the **API key** box and select **Save**.

* If Ollama is installed on your machine and signed in (`ollama signin`), you can point the provider directly at the local Ollama endpoint without providing an API key - for local models and for cloud models, using a `:cloud` suffix on the model id. See [First run with Ollama](first-run-with-ollama) for both paths.

The line changes to "A credential is stored for this provider.", the box empties,
its placeholder becomes "Replace credential", and a **Clear** button appears.

The entry must be saved before a credential can be attached, because the entry id
is the key the credential is filed under. That is why the Credential field only
appears on an entry that already exists.

If your local inference server needs no key, you can leave this empty. The
provider will dispatch unauthenticated, which is what the line above the field
tells you.

## Create the endpoint pool

Find the **Endpoints** group in the left column and click the **+** on its
header. Choose the same **Scope** you used for the provider and a name, then
**Create**.

An endpoint entry carries only the adapter - it holds no address and no
credential. The base URL and the key live on the provider entry.

## Add an endpoint entry

1. Select your endpoint pool in the left column.
2. Select **New entry**.
3. Type an **Entry id**.
4. Type a **Display name**.
5. Choose an **Adapter**.
6. Select **Add entry**.

The **Adapter** list offers exactly the adapters the running client has
registered. Today there is one, `oai-v1-chat-completions`, which covers every
OpenAI-compatible endpoint, including local servers. If the list is empty, the
client registered none and no endpoint entry can be completed.

## Create the model pool

Find the **Models** group in the left column and click the **+** on its
header. Choose the same **Scope** you chose for the provider and endpoint and a
name, then **Create**.

A pool appears under the model type heading.

## Add a model entry

1. Select your model pool in the left column.
2. Select **New entry**.
3. Type an **Entry id** for the model binding.
4. Type a **Display name**.
5. Type the **Provider model id**. This is the exact name the provider expects,
   not a label of your own. For a local Ollama server this is the model as Ollama
   knows it, for example `llama3:latest`. For cloud models through a signed-in
   local Ollama, append `:cloud`, for example `gpt-oss:120b-cloud`. For direct
   Ollama Cloud access with an API key, use the plain name, with no suffix.
6. Choose a **Provider**. The picker lists provider entries grouped by pool, each
   group labelled with the pool name and its scope.
7. Select **Add entry**.

The model entry appears in the pool. Expanded, it shows the provider you picked.

A model entry names exactly one provider entry. A provider model name belongs to
one provider, so the pairing is part of the entry rather than something each
graph sets.

The provider picker lists entries from every pool of that type, including the
other scope. Pick one in the same scope as the model entry. If you pick across
scopes, the entry saves and then fails when the run resolves it.

## Select the model and the endpoint on the instance

![instances](../images/instances.png)

1. Open the instance's configuration page. From the roster clicking the gear icon
   on the instance row, or the sidebar in the instances viewport.
2. Find the model field. On the shipped archetypes the model and endpoint
   fields sit in the **Inference** section of the instance configuration page.
3. Open the model picker and choose the model entry you created.
4. Find the endpoint field and choose the endpoint entry you created. The endpoint
   is a per-graph binding on the request builder - it is not part of the model -
   so it is chosen here, the same place the model is.
5. Select **Save** in the page header.

![instance-config](../images/instance-config.png)

The unsaved dot on the tab clears, and the instance now dispatches with that
model through that endpoint.

The values stored are references to the entries, not copies of their data. Change
the provider's base URL later and every instance using it follows.

## When it does not work

These are the messages the interface actually shows, so you can match what you
see to a cause.

| What you see                                                            | What it means                                                            | What to do                                                                |
| ----------------------------------------------------------------------- | ------------------------------------------------------------------------ | ------------------------------------------------------------------------- |
| "Model entry ... names no provider"                                     | The model entry's Provider field is empty.                               | Expand the model entry and pick a provider.                               |
| "Model entry ... names provider ..., which does not resolve"            | The provider id in the model entry is not in that scope's provider pool. | Check the provider entry still exists, and that you picked the right one. |
| The model picker offers a provider, but the run still fails to resolve  | The model and the provider are in pools of different scopes.             | Recreate the model entry against a provider in the same scope.            |
| "Provider entry ... has no base URL"                                    | The provider entry was saved without one.                                | Expand the entry and fill in the base URL.                                |
| "Endpoint entry ... names no adapter"                                   | The endpoint entry was saved without an adapter.                         | Expand the entry and choose one.                                          |
| Validation reports `missing-required-input` naming the endpoint             | No endpoint is bound in the instance's configuration.                    | Open the instance configuration page and pick an endpoint entry.          |
| Requests fail with an authentication error                              | The provider has no stored credential.                                   | Expand the provider entry and save an API key.                            |
| The adapter list is empty                                               | The running client registered no adapter.                                | Check the client terminal started cleanly.                                |
| The entry will not save and the message names the base URL              | The address is not a URL, or it is plaintext and not on this machine.    | Use `https://`, or point the entry at a local server.                     |

## Next

Once a model resolves, see [Getting around the interface](../using/interface-tour) for the window.
