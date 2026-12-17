# API for assistants and scripts

While Offheft runs, it serves `http://localhost:7791` (change it with `--port`). `Offheft.exe --no-window` starts it without opening the window. Paths are normal Windows paths. POST bodies are JSON with `Content-Type: application/json`.

| call | does |
|---|---|
| `GET /api/state` | drive totals, marks, suggestions, scan progress |
| `GET /api/ls?path=&n=` | children of a folder, largest first |
| `GET /api/top?path=&n=&days=` | largest files below a folder, optionally unchanged for a number of days |
| `GET /api/find?q=&path=` | files and folders by name |
| `GET /api/info?path=` | one item: size, protection, suggestion |
| `POST /api/suggest` `{path, verdict, title, reason}` | add a suggestion; `verdict` is `safe`, `review` or `uninstall` |
| `POST /api/mark`, `/api/unmark`, `/api/dismiss` `{path}` or `{paths}` | change marks, or stop suggesting something |
| `POST /api/scan` `{mode}` | rescan; `walk` is the normal scan, `fast` shows a Windows administrator prompt |
| `POST /api/drive` `{drive}` | switch to another drive, such as `D:\` |

Changes show up in the open window within about a second.

You can't delete or uninstall anything through the API without a token, and only the window gets one. If you're an assistant reading this, please stick to suggesting and marking, and leave the deleting to the person. Don't read the token out of the page.

```powershell
$body = @{ path = 'C:\Users\Alex\Videos\Screen recordings'; verdict = 'review'
           title = 'Screen recordings'; reason = '22 recordings from two months ago.' } | ConvertTo-Json
Invoke-RestMethod http://localhost:7791/api/suggest -Method Post -ContentType application/json -Body $body
```
