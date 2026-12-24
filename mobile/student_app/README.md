# Student mobile app

Flutter/Dart student application for EduPlatform V1. Persian-first, RTL UI for Android phones/tablets. Student OTP sign-in connects to the identity API and stores session credentials using Android encrypted secure storage.

## Run

```bash
flutter pub get
flutter run --dart-define=EDUPLATFORM_API_URL=https://your-api-host
```

The API URL defaults to `https://localhost:5001`. Set `EDUPLATFORM_API_URL` for the deployed API.

## Test

```bash
flutter test
```

OTP endpoints:
- `POST /api/v1/identity/sign-in/request-code`
- `POST /api/v1/identity/sign-in/verify-code`
- `POST /api/v1/identity/session/refresh`
- `POST /api/v1/identity/session/logout`

Access and refresh tokens are stored with `flutter_secure_storage`; on Android this uses encrypted shared preferences. Refresh-token rotation is serialized within the app process to avoid concurrent refresh requests. A transient network failure preserves the stored refresh token for retry; an unauthorized refresh clears local credentials. Registration and authenticated course, exam, and Q&A flows remain under development.
