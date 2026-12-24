# Student mobile app

Flutter/Dart student application for EduPlatform V1. Persian-first, RTL UI for Android phones/tablets. The student sign-in screen now connects to the backend OTP request and verification endpoints.

## Run

Install Flutter SDK and run:

```bash
flutter pub get
flutter run --dart-define=EDUPLATFORM_API_URL=https://your-api-host
```

The API URL defaults to `https://localhost:5001` for local development. Set `EDUPLATFORM_API_URL` for your deployment.

## Test

```bash
flutter test
```

OTP sign-in requests and verifies codes through `/api/v1/identity/sign-in/request-code` and `/api/v1/identity/sign-in/verify-code`. Token persistence and authenticated session lifecycle are intentionally pending secure-storage integration; tokens are not written to disk by this screen. Registration, course playback, exams, and Q&A remain in development.
