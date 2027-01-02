import 'dart:convert';

import 'package:eduplatform_student/account_deletion.dart';
import 'package:eduplatform_student/auth_session.dart';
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

const _sessionId = 'c27a2d4b-9a7d-4c12-9a20-31e7c2d5a011';

Future<void> _seed(_MemoryStorage storage) async {
  final refreshExpiry = DateTime.now().add(const Duration(days: 2)).toIso8601String();
  final accessExpiry = DateTime.now().add(const Duration(minutes: 10)).toIso8601String();
  await storage.write(key: 'student.session_id', value: _sessionId);
  await storage.write(key: 'student.refresh_token', value: 'refresh-token');
  await storage.write(key: 'student.refresh_expires_at', value: refreshExpiry);
  await storage.write(key: 'student.access_token', value: 'access-token');
  await storage.write(key: 'student.access_expires_at', value: accessExpiry);
}

void main() {
  test('requests a deletion code with the authenticated student session', () async {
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
        expect(request.url.path, '/api/v1/identity/account/deletion/request-code');
        expect(request.headers['authorization'], 'Bearer access-token');
        return http.Response('', 202);
      }),
    );

    await expectLater(client.requestConfirmationCode(), completes);
    expect(storage.values['student.refresh_token'], 'refresh-token');
  });

  test('clears credentials only after server confirms deletion with 204', () async {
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
        expect(request.url.path, '/api/v1/identity/account/deletion/confirm');
        expect(jsonDecode(request.body), {'code': '123456'});
        return http.Response('', 204);
      }),
    );

    await client.confirmDeletion('123456');

    expect(storage.values, isEmpty);
  });

  test('does not clear credentials for invalid OTP or unavailable service', () async {
    for (final status in [400, 429, 503]) {
      final storage = _MemoryStorage();
      await _seed(storage);
      final session = StudentAuthSession.forTesting(
        storage: storage,
        client: MockClient((_) async => http.Response('', 500)),
      );
      final client = StudentAccountDeletionClient(
        session: session,
        apiBaseUrl: 'https://api.example.test',
        client: MockClient((_) async => http.Response('', status)),
      );

      await expectLater(
        client.confirmDeletion('123456'),
        throwsA(isA<StudentAccountDeletionException>()),
      );
      expect(storage.values['student.refresh_token'], 'refresh-token');
    }
  });

  test('rejects malformed OTP locally without contacting the server', () async {
    for (final invalidCode in ['12ab', '12345', '1234567', '۱۲۳۴۵۶']) {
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
          return http.Response('', 204);
        }),
      );

      await expectLater(
        client.confirmDeletion(invalidCode),
        throwsFormatException,
        reason: 'Invalid OTP should be rejected locally: $invalidCode',
      );
      expect(requests, 0);
      expect(storage.values['student.refresh_token'], 'refresh-token');
    }
  });
}
