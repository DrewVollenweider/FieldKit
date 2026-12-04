plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.drewdidit.fieldkit"
    compileSdk = 35

    defaultConfig {
        applicationId = "com.drewdidit.fieldkit"
        minSdk = 26
        targetSdk = 35
        versionCode = 1
        versionName = "0.1.0"
    }

    // Release builds are signed with the key in FIELDKIT_KEYSTORE (a path), when it is set.
    signingConfigs {
        create("release") {
            System.getenv("FIELDKIT_KEYSTORE")?.let {
                storeFile = file(it)
                storePassword = System.getenv("FIELDKIT_KEYSTORE_PASSWORD")
                keyAlias = System.getenv("FIELDKIT_KEY_ALIAS") ?: "fieldkit"
                keyPassword = System.getenv("FIELDKIT_KEY_PASSWORD") ?: System.getenv("FIELDKIT_KEYSTORE_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            if (System.getenv("FIELDKIT_KEYSTORE") != null) signingConfig = signingConfigs.getByName("release")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17" }
}

dependencies {
    implementation("androidx.activity:activity-ktx:1.9.3")
    implementation("androidx.webkit:webkit:1.12.1")
    // QR scanning for pairing (Apache 2.0).
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")
    testImplementation("junit:junit:4.13.2")
}
