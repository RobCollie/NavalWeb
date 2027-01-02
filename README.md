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
| `fire fore b`, `fire aft b`, `fire all b` | Give guns a target: a contact's letter, or a fort's name. They keep firing while they can reach and bear |
| `hold fire` | Stop the guns |
| `ship`, `chart` | Open the ship view at sea, or go back to the full chart |
| `action stations`, `stand down` | Keep all hands at their posts, or let them eat and sleep |
| `buy 10 shells`, `sell 5 grain`, `repair`, `upgrade guns` | Harbour business |
| `build fore gun`, `build aft gun`, `build castle`, `build bunk room` | Add to the ship. Guns and the castle make her longer |

Orders complete as you type. Tab accepts the first suggestion, and the arrow keys choose another.

Guns fire in salvos that scatter, more so at long range. Neither gun can fire through the bridge, so the course you steer decides which of them can shoot. You can also press on our ship, drag to an enemy and let go to put both guns on it.

Type `help` in the game for the full list. The game saves in the browser when you dock or trade.

## Hosting

The site runs on Azure Static Web Apps. Every push to `main` is built, tested and played in Chrome, then deployed by `.github/workflows/deploy.yml`. The deploy step needs the repository secret `AZURE_STATIC_WEB_APPS_API_TOKEN`.
