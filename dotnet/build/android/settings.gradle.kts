// A built game's Android app: written by a build, from dotnet/build/android, beside the game's
// intermediate files. Google's Android Gradle plugin and the libraries the app uses come from
// Google's Maven repository and Maven Central, kept in Gradle's own folder once fetched.
pluginManagement {
    repositories {
        google()
        mavenCentral()
        gradlePluginPortal()
    }
}

dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google()
        mavenCentral()
    }
}

rootProject.name = "game"
