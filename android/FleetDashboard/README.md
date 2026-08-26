# Fleet Dashboard (Android)

A thin WebView wrapper around the `PCDiagnostics.Server` Blazor dashboard, so it installs and
launches like a native app on Android. It does not talk to any API directly — it just shows the
same web pages the dashboard already serves, over the Tailscale tailnet.

This project was scaffolded without Android Studio/the Android SDK installed on the machine that
wrote it, so it has **not** been built or run. It's a standard, minimal single-Activity WebView
app — review it in Android Studio before trusting it further.

## Before building

1. Deploy `PCDiagnostics.Server` and note its Tailscale address (e.g.
   `http://fullstack-server.<your-tailnet>.ts.net/`).
2. Edit `app/src/main/res/values/strings.xml` and set `dashboard_url` to that address.
3. If the server is only reachable over plain `http://` (no TLS cert issued via `tailscale cert`
   yet), leave `android:usesCleartextTraffic="true"` in `AndroidManifest.xml`. Remove that
   attribute once the server has a real cert and the URL is `https://`.

## Build & install

1. Install [Android Studio](https://developer.android.com/studio) (includes the SDK and Gradle).
2. Open this folder (`android/FleetDashboard`) as a project — Android Studio will generate the
   Gradle wrapper jar and sync automatically.
3. Connect an Android phone (USB debugging enabled) or start an emulator, then Run.
4. To produce an installable APK without a device attached: Build > Build Bundle(s) / APK(s) >
   Build APK(s). The APK lands in `app/build/outputs/apk/`.

## Using it

The phone needs the [Tailscale Android app](https://play.google.com/store/apps/details?id=com.tailscale.ipn)
installed and signed into the same tailnet as the server for the WebView to reach it. There's no
separate login inside the app — it shows the same staff login page as the web dashboard.
