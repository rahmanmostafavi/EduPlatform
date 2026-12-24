import 'package:eduplatform_student/auth_session.dart';
import 'package:eduplatform_student/main.dart';
import 'package:flutter_test/flutter_test.dart';

class _FakeSessionStore implements StudentSessionStore {
  bool signedIn = false;

  @override
  Future<bool> hasSession() async => signedIn;

  @override
  Future<void> logout() async {
    signedIn = false;
  }
}

void main() {
  testWidgets('Student home displays the Persian learning entry point',
      (tester) async {
    await tester.pumpWidget(
      EduPlatformStudentApp(sessionStore: _FakeSessionStore()),
    );
    await tester.pumpAndSettle();

    expect(find.text('یادگیری را از اینجا شروع کن'), findsOneWidget);
    expect(find.text('ورود / ثبت‌نام'), findsOneWidget);
    expect(find.text('دوره‌های من'), findsOneWidget);
    expect(find.text('آزمون‌ها و تمرین‌ها'), findsOneWidget);
  });

  testWidgets('Sign-in screen presents phone-based OTP entry', (tester) async {
    await tester.pumpWidget(
      EduPlatformStudentApp(sessionStore: _FakeSessionStore()),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('ورود / ثبت‌نام'));
    await tester.pumpAndSettle();

    expect(find.text('ورود با شماره موبایل'), findsOneWidget);
    expect(find.text('شماره موبایل'), findsOneWidget);
    expect(find.text('دریافت کد ورود'), findsOneWidget);
  });

  testWidgets('Restored session displays logout action', (tester) async {
    final session = _FakeSessionStore()..signedIn = true;
    await tester.pumpWidget(EduPlatformStudentApp(sessionStore: session));
    await tester.pumpAndSettle();

    expect(find.text('نشست کاربری روی این دستگاه فعال است.'), findsOneWidget);
    expect(find.text('خروج از حساب'), findsOneWidget);
  });
}
