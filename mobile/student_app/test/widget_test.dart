// ignore_for_file: deprecated_member_use

import 'package:eduplatform_student/main.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

Future<bool> _noSession() async => false;

Widget _testApp() => MaterialApp(
      home: const StudentHomePage(hasSession: _noSession),
    );

void main() {
  testWidgets('Student home displays the Persian learning entry point',
      (tester) async {
    await tester.pumpWidget(_testApp());
    await tester.pumpAndSettle();

    expect(find.text('یادگیری را از اینجا شروع کن'), findsOneWidget);
    expect(find.text('ورود / ثبت‌نام'), findsOneWidget);
    expect(find.text('دوره‌های من'), findsOneWidget);
    expect(find.text('آزمون‌ها و تمرین‌ها'), findsOneWidget);
  });

  testWidgets('Sign-in screen presents phone-based OTP entry', (tester) async {
    await tester.pumpWidget(_testApp());
    await tester.pumpAndSettle();

    await tester.tap(find.text('ورود / ثبت‌نام'));
    await tester.pumpAndSettle();

    expect(find.text('ورود با شماره موبایل'), findsOneWidget);
    expect(find.text('شماره موبایل'), findsOneWidget);
    expect(find.text('دریافت کد ورود'), findsOneWidget);
  });
}
