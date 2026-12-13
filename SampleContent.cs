namespace PalingMD;

/// <summary>Markdown shown in the first tab when PalingMD starts. Doubles as a feature showcase.</summary>
public static class SampleContent
{
    public const string Welcome =
"""
# Welcome to PalingMD

A fast, **offline** Markdown editor with a *live preview* — like writing in Word, but for Markdown.

> [!TIP]
> Hover any toolbar button to see its shortcut. Everything you see here is live-rendered as you type.

## Text formatting

**Bold**, *italic*, ***both***, ~~strikethrough~~, ==highlighted==, `inline code`, ++underline++, H~2~O, X^2^

This was \*escaped\* with a backslash — and a raw link: https://www.markdownguide.org

## Headings & anchors

### Sub-heading with a custom id {#custom-anchor}

You can link to it: `[jump](#custom-anchor)` → [jump](#custom-anchor)

## Lists

1. First
2. Second
   - Nested bullet
   - Another one
- [x] Ship the editor
- [ ] Tell a friend about PalingMD

## Tables

| Feature        | Shortcut      | Support |
| :------------- | :----------: | ------: |
| Bold           | `Ctrl+B`     | ✔ |
| Italic         | `Ctrl+I`     | ✔ |
| Table dialog    | `Ctrl+Shift+T` | ✔ |

## Code with syntax highlighting

```csharp
public static string Hello(string name)
{
    return $"Hello, {name}!";
}
```

## Flowchart (Mermaid)

```mermaid
flowchart TD
    Start(["Open PalingMD"]) --> Edit["Edit markdown"]
    Edit --> Happy{"Looks good?"}
    Happy -- "Yes" --> Save(["Ctrl+S - saved!"])
    Happy -- "No" --> Edit
```

> [!NOTE]
> Mermaid also renders sequence, class, state, ER, gantt and pie diagrams.

## Callout blocks

::: warning
 "::: warning" containers and GitHub-style alerts (like this one) are both supported.
:::

## Footnotes & definitions

PalingMD[^1] keeps everything on your machine — it works fully offline.

[^1]: Paling means "very" in Indonesian. PalingMD = the *very best* Markdown editor.

Markdown
: A lightweight markup language created by John Gruber in 2004.

## Emoji

:rocket: :tada: :bulb: — type `:rocket:` style shortcodes.

---

Made with PalingMD. Press **Ctrl+S** to save this document anywhere.
""";
}
