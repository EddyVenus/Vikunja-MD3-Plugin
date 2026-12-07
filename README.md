# Vikunja Tasks for Macro Deck 3

Show your open [Vikunja](https://vikunja.io) tasks on a Macro Deck widget and mark them as done from the deck.

<a href="https://macro-deck.app/store/com.eddyvenus.vikunja">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png">
    <img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Light.png" height="56">
  </picture>
</a>

## Requirements

- **Macro Deck** 3.0.0 or newer, on Windows (x64). macOS and Linux are not built or tested. Macro Deck provides the .NET
  runtime, so there is nothing else to install.
- **Vikunja** 2.7.1 or newer, with API tokens available. Tested with Vikunja 2.7.1 and the latest release. The plugin uses
  Vikunja's API v2. For an older Vikunja, update Vikunja or stay on plugin 1.0.0.
- The computer that runs Macro Deck must be able to reach your Vikunja address.

The plugin speaks English and Spanish and follows the language set in Macro Deck. Vikunja's own names, such as the
token permissions, stay in English as Vikunja shows them.

## Widgets

| Widget | Behavior |
| --- | --- |
| Vikunja tasks (read only) | Lists your open tasks. Pressing does nothing. |
| Vikunja tasks (checklist) | Lists your open tasks. Pressing a task marks it as done in Vikunja and removes it from the list. |

Each widget draws as many rows as fit its tile: a taller tile shows more tasks, and long titles are cut with an ellipsis.
Open the widget's settings in Macro Deck to change:

- **Tasks from**: All my tasks (default), one project or one saved filter. Each widget can show a different one, so
  you can place a "Work" widget next to a "Home" widget. Choosing a project needs the Projects: Read All permission,
  part of the recommended token (see [Token permissions](#token-permissions)); without it the setting says so and the
  widget keeps showing all your tasks. Subprojects appear as "Parent / Child" and saved filters are marked.
- **Order**: Due date (default) or Priority. Due date lists dated tasks first, soonest first, then undated ones.
  Priority lists overdue tasks first, then from Do now down to Low, with tasks without a priority last.
- **Text size (%)**: 50 to 200, default 100.
- **Card size (%)**: 50 to 200, default 100. Scales the padding and spacing of each task card.
- **Square tiles show**: List (default) or Counter. A square tile (1x1, 2x2...) can show only how many tasks are open; other shapes always show the list.

When there are more tasks than rows, swipe up for the next page and down for the previous one. It wraps around.
Every list tile shows the page in its header, like "2/4". With one page it shows the open count.
To fit more rows, lower the text or card size. Swiping needs a touch screen, so a hardware deck cannot change page.

Tasks are the open ones of the chosen source (by default every project you can access), in the chosen order. Only the first 200 open tasks of each source are read and kept, so the counter stops at 200.
The list refreshes once a minute, with one request per source however many widgets show it. If a chosen project or
filter is deleted or no longer shared with you, the tile says so.
A checked task disappears immediately from every tile that shows it. A repeating task stays on the list, because Vikunja only moves its
dates forward. If Vikunja cannot be reached the last known list stays on screen and the failure is
logged once per episode.

## Install

Install it from the Macro Deck Store.

To install from a file instead, download `com.eddyvenus.vikunja-<version>.macroDeckPlugin` from the
[Releases](https://github.com/EddyVenus/Vikunja-MD3-Plugin/releases) page, open the **Integrations** tab in Macro Deck and
install the file from there.

## Setup

1. In Vikunja open Settings, API Tokens and create a token with the **recommended** permissions, which turn on every
   feature: Tasks: Read All and Update, and Projects: Read All. The minimum is Tasks: Read All and Update; see
   [Token permissions](#token-permissions). A token made for an older version keeps working. An expiry date is
   optional: when it passes, the tiles show "Vikunja rejected the API token" and you create a new token and enter it
   again. To cut the plugin's access, delete the token in Vikunja.
2. In Macro Deck add the Vikunja integration and enter the address of your instance (for example
   `https://vikunja.example.com`) and the token. Use `https` unless Vikunja is on your own network. The connection is verified before it is saved.
3. Add a "Vikunja tasks" widget to a deck.

## Token permissions

The **recommended** token has every permission the current features use. The **minimum** is what the plugin cannot
run without. A token without a recommended permission keeps working; only the feature that needs it explains what is
missing.

| Permission in Vikunja | Minimum | Recommended | What it is for |
| --- | --- | --- | --- |
| Tasks: Read All | Yes | Yes | Reading your open tasks, of every project or of the project or filter a widget shows |
| Tasks: Update | Yes | Yes | Marking a task as done from a checklist widget |
| Projects: Read All | No | Yes | Listing your projects and saved filters in a widget's "Tasks from" setting |

Vikunja tokens cannot be edited: to add a permission, create a new token and use **Reconfigure** on the Vikunja
integration in Macro Deck.

A token made for plugin 1.0.0 also has Tasks: Read One. It is no longer used and can be left out of a new token.

## Privacy

The plugin only talks to the Vikunja instance you configure. It sends the API token as a bearer header and reads and
updates your tasks there. When you open a widget's settings it also reads the names of your projects and saved filters,
to list them under "Tasks from"; they are not stored. The token is stored in Macro Deck's encrypted secret store and is never logged. Nothing is
sent anywhere else. An `http://` address is accepted for local networks, but then the token travels unencrypted.

## Limitations

- Only checking is supported. Unchecking, creating and editing tasks are not.
- Vikunja behind a login proxy that intercepts API calls (Authelia, Cloudflare Access and similar) is not supported: the
  API must answer requests that carry the token.
- At most 200 open tasks are read per source. A hardware deck cannot change page, because it has no swipe.
- A plugin installed from a file gets no update notice: watch the repository's Releases (Watch, Custom, Releases) and
  install each new `.macroDeckPlugin` over the old one. Installed from the Store, it updates through the Store.
- The plugin is maintained by one person: there are no guaranteed response times. A future Macro Deck release may break the plugin until a new version is published.

## Development

Requires the .NET 10 SDK.

```bash
dotnet build -c Release -warnaserror
dotnet test -c Release
macrodeck-plugin test --project src/VikunjaPlugin
macrodeck-plugin build --source src/VikunjaPlugin --output ./artifacts
```

The `Live` tests talk to a real Vikunja and are skipped unless `.github/scripts/seed-vikunja.sh` has prepared one; CI
runs them against Vikunja 2.7.1 and the latest release on every pull request and once a week.

To try it in a real Macro Deck, use the "Macro Deck - Real Host" launch profile. `AGENTS.md` has the rules for changing
the code and the Store gate every release has to pass.

## Feedback

I would like to hear whether it works on your setup, and also when it does. Tell me your Vikunja version, your Windows
version and anything odd, through an issue (see below).

## Reporting problems

Open an [issue](https://github.com/EddyVenus/Vikunja-MD3-Plugin/issues/new/choose) and say which versions of the plugin,
Macro Deck and Vikunja you use and what you did. **Remove your server's address and never paste your token** in an
issue or a log. For a security problem, see [SECURITY.md](SECURITY.md). More in [CONTRIBUTING.md](CONTRIBUTING.md).

## License

MIT, see [LICENSE](LICENSE). Packages shipped with the plugin are listed in
[THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES).
