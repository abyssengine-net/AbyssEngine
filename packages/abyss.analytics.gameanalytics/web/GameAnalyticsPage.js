// The system the browser runs on, which GameAnalytics' events say they were sent from: its name as
// GameAnalytics' os_version takes it and its version, read from the user agent, as the browser tells
// no more. iOS before macOS, as an iPhone's agent says "like Mac OS X"; Android before Linux, as
// Android's says "Linux".
const systems = [
  [/Windows NT (\d+(?:\.\d+){0,2})/, "windows"],
  [/(?:iPhone|iPad|iPod).*? OS (\d+(?:_\d+){0,2})/, "ios"],
  [/Mac OS X (\d+(?:[._]\d+){0,2})/, "mac_osx"],
  [/Android (\d+(?:\.\d+){0,2})/, "android"],
  [/Linux/, "linux"],
];

export function osVersion() {
  const agent = navigator.userAgent ?? "";
  for (const [pattern, name] of systems) {
    const found = agent.match(pattern);
    if (found) {
      return `${name} ${(found[1] ?? "0").replaceAll("_", ".")}`;
    }
  }
  return "webgl 0";
}
