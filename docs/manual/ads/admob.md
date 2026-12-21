# AdMob

The **Ads: AdMob** package shows your game's ads from Google AdMob in a game built for Android or iOS. Your game's code is the same as in the editor, where [Test Ads](test-ads.md) answers.

## Set it up

1. Add **Ads: AdMob** in the Package Manager. It adds Ads too.
2. List your slots in **Edit ▸ Project Settings ▸ Ads** (see [Ads](ads.md#slots)).
3. Build for Android or iOS and run the game on a phone. With **Test Ads** on, as it starts, the game shows Google's test ads, and you need no AdMob account yet.

## Test Ads

**Project Settings ▸ Ads ▸ AdMob ▸ Test Ads** is on until you turn it off. While it's on, the game shows Google's test ads through Google's demo ad units, each system's own. They're marked as test ads, earn nothing, and are safe to click. Clicking your own ads can get your AdMob account closed, so keep Test Ads on while you make the game. A built game says in its log that it shows test ads. The iOS Simulator always gets test ads, as Google treats it as a test device.

## Publish with your own ads

1. In AdMob, add an app for each system you publish on, Android and iOS, and in each create an ad unit for each slot: **Banner** for a banner slot, **Interstitial** or **Rewarded** for the others.
2. In **Project Settings ▸ Ads ▸ AdMob**, enter each app's ID from its **App settings** page, and list each slot with its ad units' IDs.
3. Turn **Test Ads** off. From then on, Google's demo IDs are refused.

A game published on one system only leaves the other's IDs empty. A build for a system whose app ID is empty stops and says so.

| Property | Description |
| --- | --- |
| **Test Ads** | Shows Google's test ads. On by default. |
| **Android App ID** | The app ID AdMob made for the game's Android app, such as `ca-app-pub-1234567890123456~1234567890`. Google's demo app ID until you enter yours. A build puts it in the app's manifest. |
| **iOS App ID** | The app ID AdMob made for the game's iOS app. Google's demo app ID until you enter yours. A build puts it in the app's `Info.plist`. |
| **Tracking Reason** | The text of Apple's tracking prompt on iOS, which says why the game asks to track the player. |
| **Slots** | Each slot of **Project Settings ▸ Ads** with its **Android Ad Unit ID** and **iOS Ad Unit ID**, such as `ca-app-pub-1234567890123456/1234567890`. Once Test Ads is off, a slot with no ad unit for the system the game runs on shows no ad there, and the log says so. |

## Consent

Where the law needs the player's consent, AdMob asks with Google's own form, the User Messaging Platform. You write the form in AdMob, under **Privacy & messaging**: before you publish, create a message for European regulations there for your app. The player's answer is kept, and `PrivacyOptionsNeeded` says when to offer the **Privacy Options** button that opens the form again (see [Consent](ads.md#consent)).

## Apple's tracking prompt

On iOS, an ad picked for the player from what they do in other apps needs their permission, which Apple's App Tracking Transparency prompt asks. The game asks it once, after the consent form, with the **Tracking Reason** of **Project Settings ▸ Ads ▸ AdMob**. iOS shows the prompt once per install, and the player can change their answer in **Settings ▸ Privacy & Security ▸ Tracking**. Ads still show if they decline.

To explain the prompt before iOS shows it, create an **IDFA explainer** message for your iOS app in AdMob, under **Privacy & messaging**. The consent form then shows it and leads into the prompt. Without one, the game asks the prompt itself. Google's demo app ID, which Test Ads uses, has one.

A build for iOS also lists the ad networks that may buy your ads, Google's and the buyers Google names, in the app's `SKAdNetworkItems`, so Apple's SKAdNetwork can measure them.

## Made for children

With **Made For Children** ticked in **Project Settings ▸ Ads**, every ad request tells AdMob it's for a child, and AdMob shows only ads rated for general audiences. The consent form is told the player is under the age of consent. On iOS, the game never asks Apple's tracking prompt, which Apple's Kids category doesn't allow. Don't create an IDFA explainer for the app in AdMob either: the consent form shows one wherever AdMob has it, and leads into the prompt itself. While Test Ads is on, Google's demo app shows its own. The build for Android also leaves out the advertising ID permission (`com.google.android.gms.permission.AD_ID`) that Google's ads SDK asks for, as Google Play's [Families policy](https://support.google.com/googleplay/android-developer/answer/9893335) asks of a game made only for children.

## How AdMob shows ads

- **Full-screen ads** show in AdMob's own screen over the game. The game keeps running beneath, muted.
- **A banner** is as wide as the safe area and sits inside it, at its slot's edge, centered. It's loaded again at the new width when the phone turns. The safe area grows by it, so UI kept in the safe area stays clear of it.
- **A loaded full-screen ad** is shown within an hour, or loaded again.
- **AdMob itself** starts with the first ad the game asks for, once the player's consent allows it.

## See also

- [Ads](ads.md)
- [Test Ads](test-ads.md)
- [Build for Android](../getting-started/build.md#build-for-android)
- [Build for iOS](../getting-started/build.md#build-for-ios)
