# AdMob

The **Ads: AdMob** package shows your game's ads from Google AdMob in a game built for Android. Your game's code is the same as in the editor, where [Test Ads](test-ads.md) answers.

## Set it up

1. Add **Ads: AdMob** in the Package Manager. It adds Ads too.
2. List your slots in **Edit ▸ Project Settings ▸ Ads** (see [Ads](ads.md#slots)).
3. Build for Android and run the game on a phone. With **Test Ads** on, as it starts, the game shows Google's test ads, and you need no AdMob account yet.

## Test Ads

**Project Settings ▸ Ads ▸ AdMob ▸ Test Ads** is on until you turn it off. While it's on, the game shows Google's test ads through Google's demo ad units. They're marked as test ads, earn nothing, and are safe to click. Clicking your own ads can get your AdMob account closed, so keep Test Ads on while you make the game. A built game says in its log that it shows test ads.

## Publish with your own ads

1. In AdMob, add your app for Android, and create an ad unit for each slot: **Banner** for a banner slot, **Interstitial** or **Rewarded** for the others.
2. In **Project Settings ▸ Ads ▸ AdMob**, enter the **Android App ID** from the app's **App settings** page, and list each slot with its ad unit's ID.
3. Turn **Test Ads** off. From then on, Google's demo IDs are refused.

| Property | Description |
| --- | --- |
| **Test Ads** | Shows Google's test ads. On by default. |
| **Android App ID** | The app ID AdMob made for the game's Android app, such as `ca-app-pub-1234567890123456~1234567890`. Google's demo app ID until you enter yours. A build puts it in the app's manifest. |
| **Slots** | Each slot of **Project Settings ▸ Ads** with its **Android Ad Unit ID**, such as `ca-app-pub-1234567890123456/1234567890`. Once Test Ads is off, a slot not listed shows no ad, and the log says so. |

## Consent

Where the law needs the player's consent, AdMob asks with Google's own form, the User Messaging Platform. You write the form in AdMob, under **Privacy & messaging**: before you publish, create a message for European regulations there for your app. The player's answer is kept, and `PrivacyOptionsNeeded` says when to offer the **Privacy Options** button that opens the form again (see [Consent](ads.md#consent)).

## Made for children

With **Made For Children** ticked in **Project Settings ▸ Ads**, every ad request tells AdMob it's for a child, and AdMob shows only ads rated for general audiences. The consent form is told the player is under the age of consent. The build for Android also leaves out the advertising ID permission (`com.google.android.gms.permission.AD_ID`) that Google's ads SDK asks for, as Google Play's [Families policy](https://support.google.com/googleplay/android-developer/answer/9893335) asks of a game made only for children.

## How AdMob shows ads

- **Full-screen ads** show in AdMob's own screen over the game. The game keeps running beneath, muted.
- **A banner** is as wide as the safe area and sits inside it, at its slot's edge. It's loaded again at the new width when the phone turns. The safe area grows by it, so UI kept in the safe area stays clear of it.
- **A loaded full-screen ad** is shown within an hour, or loaded again.
- **AdMob itself** starts with the first ad the game asks for, once the player's consent allows it.

## See also

- [Ads](ads.md)
- [Test Ads](test-ads.md)
- [Build for Android](../getting-started/build.md#build-for-android)
