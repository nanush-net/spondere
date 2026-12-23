import { defineConfig } from 'vitepress'

// The Spondere user manual. Task-oriented pages for people running the alpha:
// setup, first run, and how to work inside the app. Distinct from the design
// wiki in Specs/, which records decided intent rather than shipped behavior.
//
// SECURITY - keep the dev server on loopback. Do not add --host to the
// docs:dev script, and do not set server.host here.
//
// `npm audit` reports 3 vulnerabilities in this tree (1 high, 2 moderate)
// with no fix available. The chain is esbuild <=0.24.2 (GHSA-67mh-4wv8-2f99,
// permissive-CORS on the dev server), propagating up through vite and
// vitepress. None of them ship - `npm run docs:build` emits static files and
// none of these packages appear in that output.
//
// The advisory requires the attacker to reach this dev server. On loopback
// the only thing that can reach it is this machine. Binding to a routable
// address turns a theoretical finding into a live one.
//
// The fix path is VitePress 2.x (currently alpha.21 as of Oct 2026), which
// pulls in Vite 8 with the patched esbuild. Do not run `npm audit fix --force`
// to get there. Revisit when VitePress 2.0 ships stable.
export default defineConfig({
  base: '/spondere/',
  lang: 'en-US',
  // Dark only, matching the application. The application has no light theme, so
  // a light variant of the manual would be a look Spondere never has.
  appearance: 'dark',
  title: 'Spondere Manual',
  description: 'How to install Spondere and work inside it.',
  // The images folder holds shots and their capture notes, not pages.
  srcExclude: ['images/**'],
  markdown: {
    // Raw HTML passthrough is off so that prose containing literal angle
    // brackets (Store<T>, <node-id>) renders as text rather than being parsed
    // as tags. Screenshot placeholders therefore use VitePress containers,
    // which are markdown and render with HTML off.
    html: false
  },
  themeConfig: {
    siteTitle: 'Spondere Manual',
    search: {
      provider: 'local'
    },
    outline: { level: [2, 3], label: 'On this page' },
    nav: [
      { text: 'Manual', link: '/' },
      { text: 'Getting started', link: '/getting-started/install' }
    ],
    sidebar: [
      {
        text: 'Spondere Overview',
        collapsed: true,
        items: [
          { text: 'Spondere Manual', link: '/' },
          { text: 'What Spondere is', link: '/getting-started/what-is-spondere' }
        ]
      },
      {
        text: 'Quick Start',
        collapsed: true,
        items: [
          { text: 'Install Spondere', link: '/getting-started/install' },
          { text: 'Connect a model', link: '/getting-started/connect-a-model' },
          { text: 'First run with Ollama', link: '/getting-started/first-run-with-ollama' }
        ]
      },
      {
        text: 'Using Spondere',
        collapsed: true,
        items: [
          { text: 'Getting around the interface', link: '/using/interface-tour' },
          { text: 'Set up a project', link: '/using/projects' },
          { text: 'Set up tools on an instance', link: '/using/instance-tools' },
          { text: 'Configure MCP servers', link: '/how-to/configuring-mcp-servers' }
        ]
      },
      {
        text: 'How to',
        collapsed: true,
        items: [
          { text: 'Extending Spondere', link: '/how-to/' },
          {
            text: 'Write a New Graph Type',
            collapsed: true,
            items: [
              { text: 'Adding a graph type', link: '/how-to/adding-a-graph-type' },
              { text: 'Adding a pool type', link: '/how-to/adding-a-pool-type' },
              { text: 'Type example', link: '/how-to/worked-example-model-ref' }
            ]
          },
          {
            text: 'Write a New Node',
            collapsed: true,
            items: [
              { text: 'Adding a node', link: '/how-to/adding-a-node' },
              { text: 'Nodes Examples', link: '/how-to/node-walkthroughs' }
            ]
          }
        ]
      },
      {
        text: 'Authoring',
        collapsed: true,
        items: [
          { text: 'Writing archetype and instance JSON files', link: '/authoring/index' },
          { text: 'Authoring with an AI assistant', link: '/authoring/authoring-with-ai' },
          {
            text: 'File formats',
            collapsed: true,
            items: [
              { text: 'Archetype file format', link: '/authoring/archetype-format' },
              { text: 'Instance file format', link: '/authoring/instance-format' }
            ]
          },
          {
            text: 'Catalogs',
            collapsed: true,
            items: [
              { text: 'Node catalog', link: '/authoring/nodes' },
              { text: 'Type catalog', link: '/authoring/types' }
            ]
          },
          {
            text: 'Rules and validation',
            collapsed: true,
            items: [
              { text: 'Graph rules', link: '/authoring/graph-rules' },
              { text: 'Config rules', link: '/authoring/config-rules' },
              { text: 'Validating what you wrote', link: '/authoring/validating' }
            ]
          },
          { text: 'Worked example: a chat pair', link: '/authoring/examples/chat-example' }
        ]
      }
    ]
  }
})
