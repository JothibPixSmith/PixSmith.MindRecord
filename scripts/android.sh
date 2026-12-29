#!/usr/bin/env bash
# Build, install and start MindRecord on a connected Android phone, and read its log.
#
#   scripts/android.sh run          build (Debug), install and start the app
#   scripts/android.sh run --logs   ...then follow the app's log
#   scripts/android.sh logs         follow the log of the running app
#   scripts/android.sh devices      list connected devices
#   scripts/android.sh uninstall    remove the app (and its data) from the phone
#
# With several devices connected, choose one: ANDROID_SERIAL=<serial> scripts/android.sh run
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$repo/src/PixSmith.MindRecord.App/PixSmith.MindRecord.App.csproj"
package="com.pixsmith.mindrecord"

export ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
if [[ -z "${JAVA_HOME:-}" ]]; then
    for jdk in "$HOME/.local/jdk-21" /usr/lib/jvm/java-21-openjdk /usr/lib/jvm/java-17-openjdk; do
        if [[ -x "$jdk/bin/java" ]]; then
            export JAVA_HOME="$jdk"
            break
        fi
    done
fi
adb="$ANDROID_HOME/platform-tools/adb"

die() {
    echo "error: $*" >&2
    exit 1
}

check_adb() {
    [[ -x "$adb" ]] || die "adb not found at $adb. Set ANDROID_HOME to your Android SDK."
}

check_build_tools() {
    command -v dotnet >/dev/null || die "dotnet is not on PATH."
    dotnet workload list 2>/dev/null | grep -q '^maui-android' \
        || die "the dotnet on PATH ($(command -v dotnet)) has no maui-android workload. Run: dotnet workload install maui-android"
    [[ -n "${JAVA_HOME:-}" ]] || die "no JDK 17 or 21 found. Set JAVA_HOME."
}

# Sets ANDROID_SERIAL to the one connected, authorised device (or keeps the one given).
choose_device() {
    check_adb
    if [[ -n "${ANDROID_SERIAL:-}" ]]; then
        return
    fi

    local devices
    mapfile -t devices < <("$adb" devices | awk 'NR > 1 && $2 == "device" { print $1 }')
    if [[ ${#devices[@]} -eq 0 ]]; then
        if "$adb" devices | grep -q unauthorized; then
            die "the phone hasn't allowed USB debugging yet. Unlock it and accept the prompt."
        fi
        die "no device found. Plug the phone in with USB debugging on, then check: scripts/android.sh devices"
    fi
    if [[ ${#devices[@]} -gt 1 ]]; then
        die "several devices connected (${devices[*]}). Pick one: ANDROID_SERIAL=<serial> $0 $*"
    fi
    export ANDROID_SERIAL="${devices[0]}"
}

follow_logs() {
    choose_device
    local pid=""
    for _ in $(seq 1 30); do
        pid="$("$adb" shell pidof -s "$package" 2>/dev/null | tr -d '\r' || true)"
        [[ -n "$pid" ]] && break
        sleep 1
    done
    [[ -n "$pid" ]] || die "$package isn't running on the phone."
    echo "Following the log of $package (pid $pid). Ctrl+C to stop."
    exec "$adb" logcat --pid="$pid"
}

case "${1:-}" in
    run)
        check_build_tools
        choose_device "$@"
        echo "Building and starting MindRecord on $ANDROID_SERIAL..."
        dotnet build "$project" -t:Run -f net10.0-android -c Debug "-p:AdbTarget=-s $ANDROID_SERIAL"
        if [[ "${2:-}" == "--logs" ]]; then
            follow_logs
        fi
        ;;
    logs)
        follow_logs
        ;;
    devices)
        check_adb
        "$adb" devices -l
        ;;
    uninstall)
        choose_device "$@"
        "$adb" uninstall "$package"
        ;;
    *)
        sed -n '2,10p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
        exit 1
        ;;
esac
