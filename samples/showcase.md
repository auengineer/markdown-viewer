---
title: Showcase
author: test fixture
---

# Markdown Viewer showcase

A fixture for eyeballing the renderer. Every block below should look right in **both**
light and dark themes.

## Text and emphasis

Regular text with *italic*, **bold**, ***both***, ~~strikethrough~~, `inline code`,
and a [link to a heading](#tables) plus an [external link](https://example.com).

Autolinks work too: https://github.com

> A blockquote, which should sit behind a coloured left border.
>
> With a second paragraph inside it.

---

## Lists

1. Ordered item
2. Another, with a nested list
   - Nested bullet
   - Another nested bullet
     - Third level
3. Back to the top level

- [x] A completed task
- [ ] An incomplete task
- [ ] Another one

Term
:   A definition list entry

Another term
:   Its definition

## Tables

| Language | Extension | Highlighted |
|----------|-----------|:-----------:|
| C#       | `.cs`     | yes         |
| Rust     | `.rs`     | yes         |
| YAML     | `.yml`    | yes         |
| Brainfuck| `.bf`     | no          |

## Code blocks

```csharp
// Comments should not swallow the keywords that follow them.
public sealed record Document(string Path, int Length)
{
    private const string Marker = "keyword-inside-a-string: if else return";

    public static async Task<Document> LoadAsync(string path)
    {
        var text = await File.ReadAllTextAsync(path);
        return new Document(path, text.Length); // 0xDEAD_BEEF, 1_000, 3.14e-2
    }
}
```

```python
def fibonacci(n: int) -> list[int]:
    """Docstring with a # that is not a comment."""
    values = [0, 1]
    while len(values) < n:
        values.append(values[-1] + values[-2])
    return values  # trailing comment
```

```rust
#[derive(Debug, Clone)]
pub struct Point { x: f64, y: f64 }

impl Point {
    pub fn distance(&self, other: &Point) -> f64 {
        ((self.x - other.x).powi(2) + (self.y - other.y).powi(2)).sqrt()
    }
}
```

```bash
#!/usr/bin/env bash
set -euo pipefail
for file in "${FILES[@]}"; do
  grep -n "TODO" "$file" || echo "clean: $file"
done
```

```json
{
  "name": "markdown-viewer",
  "version": "1.0.0",
  "enabled": true,
  "ports": [8080, 8443],
  "nested": { "key": null }
}
```

```sql
SELECT u.name, COUNT(*) AS total
FROM users AS u
INNER JOIN orders o ON o.user_id = u.id
WHERE u.created_at >= '2024-01-01' AND u.active IS NOT NULL
GROUP BY u.name
ORDER BY total DESC
LIMIT 10;
```

```yaml
version: "3.9"
services:
  viewer:
    image: markdown-viewer:latest
    environment:
      - THEME=auto      # inline comment
    ports: [8080:8080]
```

```diff
 unchanged line
-removed line
+added line
@@ -1,4 +1,4 @@
```

```
A fence with no language should render as plain, unhighlighted text.
```

## Long section for scrolling

### Subsection A

Lorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor
incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud
exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.

### Subsection B

Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat
nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui
officia deserunt mollit anim id est laborum.

### Subsection C

Sed ut perspiciatis unde omnis iste natus error sit voluptatem accusantium doloremque
laudantium, totam rem aperiam, eaque ipsa quae ab illo inventore veritatis.

#### A fourth-level heading

#### Another fourth-level heading

##### A fifth-level heading

## Images

A missing image should degrade to a labelled placeholder rather than a silent gap:

![An image that does not exist](./no-such-image.png)

## Keyboard

Press <kbd>Ctrl</kbd> + <kbd>F</kbd> to search, <kbd>Ctrl</kbd> + <kbd>E</kbd> to edit.
