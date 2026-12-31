import 'dart:async';
import 'dart:convert';

import 'package:eduplatform_student/auth_session.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

class _MemoryCredentialStorage implements StudentCredentialStorage {
  final Map<String, String> values = {};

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
final _future = DateTime.now().toUtc().add(const Duration(days: 30)).toIso8601String();
final _accessFuture =
    DateTime.now().toUtc().add(const Duration(minutes: 15)).toIso8601String();

Map<String, dynamic> _signInResponse() => {
      'sessionId': _sessionId,
      'studentAccountId': '11111111-2222-3333-4444-555555555555',
      'refreshToken': 'refresh-token-1',
      'refreshTokenExpiresAt': _future,
      'accessToken': 'access-token-1',
      'accessTokenExpiresAt': _accessFuture,
    };

http.Response _refreshResponse({
  String refreshToken = 'refresh-token-2',
  String accessToken = 'access-token-2',
}) =>
    http.Response(
      jsonEncode({
        'sessionId': _sessionId,
        'studentAccountId': '11111111-2222-3333-4444-555555555555',
        'refreshToken': refreshToken,
        'refreshTokenExpiresAt': _future,
        'accessToken': accessToken,
        'accessTokenExpiresAt': _accessFuture,
      }),
      200,
      headers: {'content-type': 'application/json'},
    );

void main() {
  late _MemoryCredentialStorage storage;

  StudentAuthSession createSession(http.Client client) => StudentAuthSession.forTesting(
        storage: storage,
        client: client,
      );

  setUp(() {
    storage = _MemoryCredentialStorage();
  });

  test('saves a complete sign-in response and restores a valid session', () async {
    final session = createSession(MockClient((_) async => http.Response('', 500)));

    await session.saveFromSignIn(_signInResponse());

    expect(await session.hasSession(), isTrue);
    expect(storage.values['student.session_id'], _sessionId);
    expect(storage.values['student.refresh_token'], 'refresh-token-1');
    expect(storage.values['student.access_token'], 'access-token-1');
    expect(await session.validAccessToken(), 'access-token-1');
  });

  test('rejects incomplete or expired sign-in responses', () async {
    final session = createSession(MockClient((_) async => http.Response('', 500)));

    await expectLater(
      session.saveFromSignIn({'sessionId': _sessionId}),
      throwsFormatException,
    );
    final invalid = _signInResponse()..['accessTokenExpiresAt'] = 'not-a-date';
    await expectLater(session.saveFromSignIn(invalid), throwsFormatException);
    expect(storage.values, isEmpty);
  });

  test('coalesces concurrent refresh requests into one network operation', () async {
    await storage.write(key: 'student.refresh_token', value: 'refresh-token-1');
    final completer = Completer<http.Response>();
    var requestCount = 0;
    final session = createSession(MockClient((_) {
      requestCount++;
      return completer.future;
    }));

    final first = session.refresh();
    final second = session.refresh();
    await Future<void>.delayed(Duration.zero);
    expect(requestCount, 1);

    completer.complete(_refreshResponse());
    expect(await first, 'access-token-2');
    expect(await second, 'access-token-2');
    expect(storage.values['student.refresh_token'], 'refresh-token-2');
  });

  test('clears local credentials when server rejects the refresh token', () async {
    await sessionSeed(storage);
    final session = createSession(MockClient((_) async => http.Response('', 401)));

    expect(await session.refresh(), isNull);
    expect(storage.values, isEmpty);
  });

  test('preserves credentials after transient server errors', () async {
    await storage.write(key: 'student.refresh_token', value: 'refresh-token-1');
    final session = createSession(MockClient((_) async => http.Response('', 503)));

    expect(await session.refresh(), isNull);
    expect(storage.values['student.refresh_token'], 'refresh-token-1');
  });


  test('logout prevents a late refresh response from restoring credentials', () async {
    await sessionSeed(storage);
    final refreshResponse = Completer<http.Response>();
    final session = createSession(MockClient((request) async {
      if (request.url.path.endsWith('/session/refresh')) {
        return refreshResponse.future;
      }
      if (request.url.path.endsWith('/session/logout')) {
        return http.Response('', 204);
      }
      return http.Response('', 404);
    }));

    final pendingRefresh = session.refresh();
    await Future<void>.delayed(Duration.zero);
    await session.logout();
    refreshResponse.complete(_refreshResponse());

    expect(await pendingRefresh, isNull);
    expect(storage.values, isEmpty);
  });

  test('malformed successful refresh response does not overwrite stored credentials', () async {
    await storage.write(key: 'student.refresh_token', value: 'refresh-token-1');
    final session = createSession(MockClient((_) async => http.Response(
          jsonEncode({'sessionId': _sessionId, 'refreshToken': 'rotated'}),
          200,
          headers: {'content-type': 'application/json'},
        )));

    expect(await session.refresh(), isNull);
    expect(storage.values['student.refresh_token'], 'refresh-token-1');
    expect(storage.values.containsKey('student.access_token'), isFalse);
  });

  test('reuses the persisted refresh request ID after a lost response', () async {
    await storage.write(key: 'student.refresh_token', value: 'refresh-token-1');
    final requestIds = <String>[];
    var attempts = 0;
    final session = createSession(MockClient((request) async {
      final body = jsonDecode(request.body) as Map<String, dynamic>;
      requestIds.add(body['refreshRequestId'] as String);
      attempts++;
      if (attempts == 1) throw Exception('response lost');
      return _refreshResponse();
    }));

    expect(await session.refresh(), isNull);
    expect(storage.values['student.refresh_request_id'], isNotNull);
    expect(await session.refresh(), 'access-token-2');
    expect(requestIds, hasLength(2));
    expect(requestIds[0], requestIds[1]);
    expect(storage.values.containsKey('student.refresh_request_id'), isFalse);
  });

  test('logout clears local credentials even when server is unreachable', () async {
    await sessionSeed(storage);
    final session = createSession(MockClient((_) async {
      throw Exception('network unavailable');
    }));

    await session.logout();

    expect(storage.values, isEmpty);
  });
}

Future<void> sessionSeed(_MemoryCredentialStorage storage) async {
  for (final entry in {
    'student.session_id': _sessionId,
    'student.refresh_token': 'refresh-token-1',
    'student.refresh_expires_at': _future,
    'student.access_token': 'access-token-1',
    'student.access_expires_at': _accessFuture,
  }.entries) {
    await storage.write(key: entry.key, value: entry.value);
  }
}
