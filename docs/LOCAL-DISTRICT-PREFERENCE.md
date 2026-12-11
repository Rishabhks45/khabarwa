# District preference on the public website

The homepage opens statewide on a first visit. The location button next to the existing district selector asks the browser for one location fix only after a click. On a matching active Bihar district, it opens the existing district feed. Both manual and detected choices save only the district slug in first-party local storage (not GPS coordinates, address, or a history). Opening the home URL on a subsequent visit restores the district with no new location request. Visitors can always select another district or use “बिहार की सभी खबरें” to clear the preference. Shared deep links retain their original destination.

The lookup runs in the browser with a static Bihar-only file from the same app. There is no reverse-geocoding API, IP-based inference, background location, or location telemetry. Insecure or unsupported browsers, denied permissions, timeout, out-of-coverage locations, inactive districts, and ambiguous points near a boundary all leave the manual selector available. Geolocation requires HTTPS in production. The public document policy allows its own origin only.

## Refreshing the boundary dataset

The 38 boundaries are an approximate matching aid, not an official boundary determination. See [source and license](../src/Khabarwa.UI/wwwroot/geo/NOTICE.txt). Download its pinned simplified snapshot and run `python tools/geo/build-bihar-districts.py path/to/geoBoundaries-IND-ADM2_simplified.geojson`. The script validates a one-to-one match to current seed slugs. Check changes to district names and boundaries against official records before updating the snapshot or slug mapping. No block-level inference is attempted.

## Test

Run the Playwright tests matching `district geolocation|manual district choice|custom public district selector`. They cover a valid reading near Patna, permission denial, out-of-coverage and low accuracy readings, a boundary reading, restoring a preference, clearing it, and a manual choice while detection is in flight.
