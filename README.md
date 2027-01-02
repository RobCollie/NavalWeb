# Bearing 045

A pixel game in the browser. You command a small battleship by typing orders. Ten sailors carry the shells, stoke the engines, eat and sleep while you hunt ships, shell forts, trade between ports and chart an unknown sea.

It is a static site written in C# with Blazor WebAssembly on .NET 10.

## Run it

```
dotnet run --project src/NavalWeb
dotnet test tests/NavalWeb.Game.Tests
```

## Layout

| Path | What it holds |
| --- | --- |
| `src/NavalWeb.Game` | The whole game as a plain C# library: world, ship, crew, orders and pixel drawing |
| `src/NavalWeb` | The Blazor page that shows it. `browser.js` copies pixels to the canvas and stores the save |
| `tests/smoke` | Plays the published site in Chrome |
| `tests/NavalWeb.Game.Tests` | Tests for the game library |

## Orders

| Order | Effect |
| --- | --- |
| `leave harbour`, `dock` | Put to sea, or enter a port within 800 m |
| `course 045`, `speed 12`, `ahead full`, `stop` | Steer by hand |
| `plot 045 4000 090 2500` | Follow legs of bearing and metres |
| `zoom out`, `zoom in` | Show more or less of the chart. The mouse wheel works too |
| `drop anchor`, `weigh anchor` | Hold position, or get under way |
| `fire fore 120 4000` | Fire `fore`, `aft` or `all` on a bearing and range |
| `solve B` | Get a firing solution on contact B, ready to send |
| `ship`, `chart` | Open the ship view at sea, or go back to the full chart |
| `action stations`, `stand down` | Keep all hands at their posts, or let them eat and sleep |
| `buy 10 shells`, `sell 5 grain`, `repair`, `upgrade guns` | Harbour business |

Orders complete as you type. Tab accepts the first suggestion, and the arrow keys choose another. `fire` offers a firing solution on every ship in sight, and its last sighting, and a name works in place of the numbers: `fire aft b`, `course ravnsholm`.

You can also aim by hand, with a mouse or a finger. Press on our ship and yellow marks show where a shell would meet each enemy. Drag to one and let go to fire.

Type `help` in the game for the full list. The game saves in the browser when you dock or trade.

## Hosting

The site runs on Azure Static Web Apps. Every push to `main` is built, tested and played in Chrome, then deployed by `.github/workflows/deploy.yml`. The deploy step needs the repository secret `AZURE_STATIC_WEB_APPS_API_TOKEN`.
