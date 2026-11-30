# DevBridge

Dieses Werkzeug existiert **nur für Entwicklung und Tests**. Es ist nicht Teil des ausgelieferten Programms und wird von der Anwendung nicht referenziert; das Produkt selbst enthält keinen Webserver.

Es zeigt die Oberfläche aus `src/AVTool.Ui/wwwroot` im Browser und leitet `POST /api` an `UiApi.Call` weiter – so lässt sich die echte Oberfläche unter Linux/macOS gegen den echten Kern prüfen.

    dotnet run --project tools/DevBridge -- --port 5177            # frische, leere Datenbank im Temp-Ordner
    node tools/DevBridge/e2e.mjs                                    # Kompletter Durchlauf mit Playwright, Bilder nach docs/bilder/web

Schalter: `--db <pfad>` vorhandene Datenbank, `--beispiele` Beispielwerte behalten, `--eingebettet` Oberfläche aus den eingebetteten Ressourcen statt von der Platte.
