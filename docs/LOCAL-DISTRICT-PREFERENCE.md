# Automatic district selection on the public website

The home feed renders without waiting for location. On a first home visit with no stored choice, the browser is asked for one location fix without a separate site button. The browser still owns permission. If allowed and the reading matches an active Bihar district, the app opens that district feed automatically. Shared deep links do not request location or redirect.

Manual changes always win. A known district is restored on later home visits without asking for location again. “बिहार की सभी खबरें” remembers a statewide preference until the visitor chooses a district manually. For requests that would prompt, a tab makes at most one attempt per session where storage is available. Denied, inaccurate or unavailable readings quietly leave the statewide feed and district selector in place.

The lookup is in the browser using a public same-origin file. The app does not send or store GPS coordinates, use IP-based inference, or track location in the background. Local storage keeps only a district slug or a statewide preference. The feature requires HTTPS in production.

The 38 district boundaries are approximate and not legal boundaries. See [source and license](../src/Khabarwa.UI/wwwroot/geo/NOTICE.txt). Regenerate using `python tools/geo/build-bihar-districts.py path/to/geoBoundaries-IND-ADM2_simplified.geojson` and the pinned snapshot in the notice. No block-level inference is attempted.
