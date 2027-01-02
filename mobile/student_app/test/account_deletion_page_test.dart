import 'dart:convert';

import 'package:eduplatform_student/account_deletion.dart';
import 'package:eduplatform_student/account_deletion_page.dart';
import 'package:eduplatform_student/auth_session.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

class _MemoryStorage implements StudentCredentialStorage {
  final values = <String, String>{};
  @override
  Future<String?> read({required String key}) async => values[key];
  @override
  Future<void> write({required String key, required String value}) async {
    values[key] = value;
  }
  @override
  Future<void> delete({required String key}) async {
    values.remove(key);
  }
}

Future<void> _seed(_MemoryStorage storage) async {
  await storage.write(key: 'student.refresh_token', value: 'refresh');
  await storage.write(
    key: 'student.refresh_expires_at',
    value: DateTime.now().add(const Duration(days: 2)).toIso8601String(),
  );
  await storage.write(key: 'student.access_token', value: 'access');
  await storage.write(
    key: 'student.access_expires_at',
    value: DateTime.now().add(const Duration(minutes: 5)).toIso8601String(),
  );
}

void main() {
  testWidgets('requires warning acknowledgement before requesting deletion OTP',
      (tester) async {
    final storage = _MemoryStorage();
    await _seed(storage);
    final session = StudentAuthSession.forTesting(
      storage: storage,
      client: MockClient((_) async => http.Response('', 500)),
    );
    var requests = 0;
    final client = StudentAccountDeletionClient(
      session: session,
      apiBaseUrl: 'https://api.example.test',
      client: MockClient((_) async {
        requests++;
        return http.Response('', 202);
      }),
    );

    await tester.pumpWidget(MaterialApp(
      home: StudentAccountDeletionPage(client: client),
    ));
    await tester.tap(find.text('ارسال کد تأیید'));
    await tester.pumpAndSettle();

    expect(requests, 0);
    expect(find.text('ابتدا پیامدهای حذف دائمی حساب را تأیید کنید.'), findsOneWidget);
  });

  testWidgets('shows OTP field after acknowledged warning and accepted request',
      (tester) async {
    final storage = _MemoryStorage();
    await _seed(storage);
    final session = StudentAuthSession.forTesting(
      storage: storage,
      client: MockClient((_) async => http.Response('', 500)),
    );
    final client = StudentAccountDeletionClient(
      session: session,
      apiBaseUrl: 'https://api.example.test',
      client: MockClient((_) async => http.Response('', 202)),
    );

    await tester.pumpWidget(MaterialApp(
      home: StudentAccountDeletionPage(client: client),
    ));
    await tester.tap(find.byType(CheckboxListTile));
    await tester.tap(find.text('ارسال کد تأیید'));
    await tester.pumpAndSettle();

    expect(find.text('کد تأیید پیامک‌شده'), findsOneWidget);
    expect(find.text('تأیید نهایی و حذف حساب'), findsOneWidget);
  });

  testWidgets('confirmed deletion clears credentials and returns success',
      (tester) async {
    final storage = _MemoryStorage();
    await _seed(storage);
    final session = StudentAuthSession.forTesting(
      storage: storage,
      client: MockClient((_) async => http.Response('', 500)),
    );
    final client = StudentAccountDeletionClient(
      session: session,
      apiBaseUrl: 'https://api.example.test',
      client: MockClient((request) async {
        if (request.url.path.endsWith('/request-code')) {
          return http.Response('', 202);
        }
        expect(jsonDecode(request.body), {'code': '654321'});
        return http.Response('', 204);
      }),
    );

    bool? deletionResult;
    await tester.pumpWidget(MaterialApp(
      home: Builder(builder: (context) => Scaffold(
        body: Center(
          child: ElevatedButton(
            onPressed: () async {
              final result = await Navigator.of(context).push<bool>(
                MaterialPageRoute(
                  builder: (_) => StudentAccountDeletionPage(client: client),
                ),
              );
              deletionResult = result;
              if (context.mounted) {
                ScaffoldMessenger.of(context).showSnackBar(
                  SnackBar(content: Text('deleted:$result')),
                );
              }
            },
            child: const Text('open'),
          ),
        ),
      )),
    ));
    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(CheckboxListTile));
    await tester.tap(find.text('ارسال کد تأیید'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), '654321');
    await tester.tap(find.text('تأیید نهایی و حذف حساب'));
    await tester.pumpAndSettle();

    expect(storage.values, isEmpty);
    expect(deletionResult, isTrue);
  });
}
