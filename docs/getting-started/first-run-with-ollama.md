# First run with Ollama

This page takes you from nothing to an agent on Ollama. It covers the whole
path: install, pairing, your account, and the model.

Spondere ships with the entries you need. The shared pools contain an
Ollama Cloud provider, an Ollama Local provider, a chat completions endpoint,
and one model, Inkling 2 Small, which points at Ollama Cloud. The shipped
instances already use that model and endpoint. You do not create pools. You
either paste one credential or change one model selection.

Two ways to run. Pick one.

- **Ollama Cloud.** Requests go to `https://ollama.com`. You need an Ollama
  account, an API key, and a plan with cloud access.
- **Local Ollama.** Requests go to the Ollama on this machine at
  `http://localhost:11434`. Local models run on your machine. If your local
  Ollama is signed in, it can also run cloud models for you, with no API key
  in Spondere.

## Step 1: Install Spondere

Follow [Install Spondere](install). If you install the released version, you
start two programs and open `http://localhost:9191`. If you build from code,
you build the interface first, then start both, and open
`http://localhost:10091`.

## Step 2: Pair the client with the server

On its first start, while the installation has no account yet, the server
prints a pairing token that starts with `spondere://pair`. Copy the whole
line.

Paste it into the pairing screen and select **Pair**. The token is single
use and it expires. If it lapses, restart the server and it prints a fresh
one. The full details are in [Install Spondere](install).

## Step 3: Create your account

Fill in **Name**, **Email**, and **Password**. Select **Create account**.
You are signed in and the workspace opens.

## Step 4: Connect Ollama

### Option A: Ollama Cloud

1. Sign in at `https://ollama.com/signin`.
2. Open `https://ollama.com/settings/keys` and create an API key. Copy it.
   Keys do not expire. You revoke them on the same page.
3. In Spondere, select **Pools** in the left icon bar.
4. Find the **Shared Providers** pool. Expand the **Ollama Cloud** entry.
5. Paste the key into the **API key** box. Select **Save**.

Done. The instances already ship with Inkling 2 Small on Ollama Cloud.

### Option B: Local Ollama

1. Install Ollama from `https://ollama.com/download`.
2. Sign the local install in. This is required for cloud models, and harmless
   otherwise:

   ```bash
   ollama signin
   ```

You do not paste a key. The Ollama Local entry stays without a credential,
and the local endpoint accepts unauthenticated requests.

The shipped model, Inkling 2 Small, runs on Ollama Cloud. It does not run on
local Ollama. Pick another model, as below.

## Step 5: Use a different model (optional)

Skip this if the shipped model is what you want. It applies to both options
above, for example a local model, a `:cloud` model through your signed-in
local Ollama, or a different model on Ollama Cloud.

1. In **Pools**, find **Shared Models**, or create a model pool of your own.
2. Select **New entry**.
3. Pick the **Provider**: **Ollama Local** for local models and for cloud
   models run through your signed-in local Ollama, or **Ollama Cloud** for
   direct cloud access.
4. Set the **Entry id** and the **Display name**.
5. Set the **Provider model id**. Once you pick a provider, the field fetches
   that provider's model list. Choose from the list. If the provider does not
   answer, type the id instead. A local model must be pulled before it
   appears in the list. Through your signed-in local Ollama, cloud models
   carry a `:cloud` suffix. Direct Ollama Cloud ids carry no suffix.
6. Select **Add entry**.
7. Open the instance's configuration page. Use the gear icon on the
   instance row in the roster.
8. In the **Inference** section, open the model picker and pick your model.
9. Select **Save**.

The **Endpoint** field already binds to the shipped chat completions
endpoint. Leave it.

## Check that it works

Open a stream on the instance and send a message. A reply means the model,
the key, and the endpoint are all correct.

## When something does not work

| What you see                           | What it means                                  | What to do                                                                        |
| -------------------------------------- | ---------------------------------------------- | --------------------------------------------------------------------------------- |
| 404 or "model not found"               | The model id does not match how you reach it.   | Option A: plain name from Ollama's model list. Option B cloud: add `:cloud`. Local model: pull it first. |
| 401 from Ollama Cloud                  | The key is missing, wrong, or revoked.          | Open `https://ollama.com/settings/keys`. Re-save the key on the Ollama Cloud entry. |
| Connection refused on `localhost:11434` | Ollama is not running.                          | Start Ollama. Check that `ollama list` responds.                                  |
| Cloud model fails on local Ollama      | Your local Ollama is not signed in.             | Run `ollama signin`.                                                              |
| Cloud requests fail with a valid key   | Your account has no cloud plan or credits.      | Check your plan at `https://ollama.com`.                                          |
| The run fails to resolve the model     | The model and provider entries disagree.        | Check the model entry names an existing provider entry. Use **Ollama Local** for local and `:cloud` models, **Ollama Cloud** for direct cloud. |

For anything not listed here, see [Connect a model](connect-a-model).

## Next

[Connect a model](connect-a-model) covers the pool system in full, including
scopes and how credentials are stored. [Getting around the
interface](../using/interface-tour) shows where everything lives.
