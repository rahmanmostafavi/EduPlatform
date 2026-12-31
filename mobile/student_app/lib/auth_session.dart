import 'dart:async';
import 'dart:convert';
import 'dart:math' as math;

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

const _apiBaseUrl = String.fromEnvironment(
  'EDUPLATFORM_API_URL',
  defaultValue: 'https://localhost:5001',
);

abstract interface class StudentCredentialStorage {
  Future<String?> read({required String key});
  Future<void> write({required String key, required String value});
  Future<void> delete({required String key});
}

class _FlutterStudentCredentialStorage implements StudentCredentialStorage {
  _FlutterStudentCredentialStorage()
      : _storage = const FlutterSecureStorage(
          aOptions: AndroidOptions(encryptedSharedPreferences: true),
        );

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read({required String key}) => _storage.read(key: key);

  @override
  Future<void> write({required String key, required String value}) =>
      _storage.write(key: key, value: value);

  @override
  Future<void> delete({required String key}) => _storage.delete(key: key);
}

class StudentAuthSession {
  StudentAuthSession._({
    required StudentCredentialStorage storage,
    required http.Client client,
  })  : _storage = storage,
        _client = client;

  static final StudentAuthSession instance = StudentAuthSession._(
    storage: _FlutterStudentCredentialStorage(),
    client: http.Client(),
  );

  /// Creates an isolated session manager for tests or alternate app scopes.
  StudentAuthSession.forTesting({
    required StudentCredentialStorage storage,
    required http.Client client,
  })  : _storage = storage,
        _client = client;

  final StudentCredentialStorage _storage;
  final http.Client _client;

  static const _sessionIdKey = 'student.session_id';
  static const _studentAccountIdKey = 'student.account_id';
  static const _refreshTokenKey = 'student.refresh_token';
  static const _refreshExpiresAtKey = 'student.refresh_expires_at';
  static const _accessTokenKey = 'student.access_token';
  static const _accessExpiresAtKey = 'student.access_expires_at';
  static const _refreshRequestIdKey = 'student.refresh_request_id';

  Future<String?>? _refreshInFlight;
  Future<void> _storageLock = Future<void>.value();
  int _credentialGeneration = 0;

  Future<T> _withStorageLock<T>(Future<T> Function() action) async {
    final previous = _storageLock;
    final release = Completer<void>();
    _storageLock = release.future;
    await previous;
    try {
      return await action();
    } finally {
      release.complete();
    }
  }

  Future<void> saveFromSignIn(Map<String, dynamic> response) async {
    final sessionId = response['sessionId'] as String?;
    final studentAccountId = response['studentAccountId'] as String?;
    final refreshToken = response['refreshToken'] as String?;
    final accessToken = response['accessToken'] as String?;
    final refreshExpiresAt = response['refreshTokenExpiresAt'] as String?;
    final accessExpiresAt = response['accessTokenExpiresAt'] as String?;
    if (sessionId == null ||
        sessionId.isEmpty ||
        studentAccountId == null ||
        !_guidPattern.hasMatch(studentAccountId) ||
        refreshToken == null ||
        refreshToken.isEmpty ||
        accessToken == null ||
        accessToken.isEmpty ||
        !_isValidFutureTimestamp(refreshExpiresAt) ||
        !_isValidFutureTimestamp(accessExpiresAt)) {
      throw const FormatException('پاسخ نشست سرور ناقص یا نامعتبر است.');
    }

    final generation = ++_credentialGeneration;
    await _withStorageLock(() async {
      if (generation != _credentialGeneration) return;
      await _storage.write(key: _sessionIdKey, value: sessionId);
        await _storage.write(key: _studentAccountIdKey, value: studentAccountId.toLowerCase());
      await _storage.write(key: _studentAccountIdKey, value: studentAccountId.toLowerCase());
      await _storage.write(key: _refreshTokenKey, value: refreshToken);
      await _storage.write(key: _refreshExpiresAtKey, value: refreshExpiresAt!);
      await _storage.write(key: _accessTokenKey, value: accessToken);
      await _storage.write(key: _accessExpiresAtKey, value: accessExpiresAt!);
      await _storage.delete(key: _refreshRequestIdKey);
    });
  }

  Future<String?> studentAccountId() => _storage.read(key: _studentAccountIdKey);

  Future<bool> hasSession() async {
    final refreshToken = await _storage.read(key: _refreshTokenKey);
    final expiry = await _storage.read(key: _refreshExpiresAtKey);
    if (refreshToken == null || refreshToken.isEmpty) return false;
    final expiresAt = expiry == null ? null : DateTime.tryParse(expiry);
    return expiresAt != null && expiresAt.isAfter(DateTime.now());
  }

  Future<String?> validAccessToken() async {
    final token = await _storage.read(key: _accessTokenKey);
    final expiry = await _storage.read(key: _accessExpiresAtKey);
    final expiresAt = expiry == null ? null : DateTime.tryParse(expiry);
    if (token != null &&
        token.isNotEmpty &&
        expiresAt != null &&
        expiresAt.isAfter(DateTime.now().add(const Duration(seconds: 30)))) {
      return token;
    }
    return refresh();
  }

  Future<String?> refresh() {
    final current = _refreshInFlight;
    if (current != null) return current;
    final operation = _performRefresh();
    _refreshInFlight = operation;
    return operation.whenComplete(() => _refreshInFlight = null);
  }

  Future<String?> _performRefresh() async {
    final generation = _credentialGeneration;
    final refreshToken = await _storage.read(key: _refreshTokenKey);
    if (refreshToken == null || refreshToken.isEmpty) return null;
    final refreshRequestId = await _withStorageLock(() async {
      if (generation != _credentialGeneration) return null;
      final existing = await _storage.read(key: _refreshRequestIdKey);
      final requestId = existing ?? _newRequestId();
      await _storage.write(key: _refreshRequestIdKey, value: requestId);
      return requestId;
    });
    if (refreshRequestId == null) return null;
    try {
      final response = await _client
          .post(
            Uri.parse('$_apiBaseUrl/api/v1/identity/session/refresh'),
            headers: {'Content-Type': 'application/json'},
            body: jsonEncode({'refreshToken': refreshToken, 'refreshRequestId': refreshRequestId}),
          )
          .timeout(const Duration(seconds: 20));
      if (response.statusCode == 401) {
        await clear();
        return null;
      }
      if (response.statusCode != 200) return null;

      final data = jsonDecode(response.body) as Map<String, dynamic>;
      final sessionId = data['sessionId'] as String?;
      final studentAccountId = data['studentAccountId'] as String?;
      final rotated = data['refreshToken'] as String?;
      final access = data['accessToken'] as String?;
      final refreshExpiry = data['refreshTokenExpiresAt'] as String?;
      final accessExpiry = data['accessTokenExpiresAt'] as String?;
      if (sessionId == null ||
          sessionId.isEmpty ||
          studentAccountId == null ||
          !_guidPattern.hasMatch(studentAccountId) ||
          rotated == null ||
          rotated.isEmpty ||
          access == null ||
          access.isEmpty ||
          !_isValidFutureTimestamp(refreshExpiry) ||
          !_isValidFutureTimestamp(accessExpiry)) {
        return null;
      }

      final persisted = await _withStorageLock(() async {
        if (generation != _credentialGeneration) return false;
        await _storage.write(key: _sessionIdKey, value: sessionId);
        await _storage.write(key: _refreshTokenKey, value: rotated);
        await _storage.write(key: _refreshExpiresAtKey, value: refreshExpiry!);
        await _storage.write(key: _accessTokenKey, value: access);
        await _storage.write(key: _accessExpiresAtKey, value: accessExpiry!);
        await _storage.delete(key: _refreshRequestIdKey);
        return true;
      });
      return persisted ? access : null;
    } catch (_) {
      // Preserve credentials after transient network failures for a later retry.
      return null;
    }
  }

  Future<void> logout() async {
    // Invalidate in-flight refresh/sign-in writes before contacting the server.
    _credentialGeneration++;
    final token = await _storage.read(key: _refreshTokenKey);
    if (token != null && token.isNotEmpty) {
      try {
        await _client
            .post(
              Uri.parse('$_apiBaseUrl/api/v1/identity/session/logout'),
              headers: {'Content-Type': 'application/json'},
              body: jsonEncode({'refreshToken': token}),
            )
            .timeout(const Duration(seconds: 15));
      } catch (_) {
        // Clear local credentials even if the server is unreachable.
      }
    }
    await clear();
  }

  Future<void> clear() async {
    _credentialGeneration++;
    await _withStorageLock(() async {
      await Future.wait([
        _storage.delete(key: _sessionIdKey),
        _storage.delete(key: _refreshTokenKey),
        _storage.delete(key: _refreshExpiresAtKey),
        _storage.delete(key: _accessTokenKey),
        _storage.delete(key: _accessExpiresAtKey),
        _storage.delete(key: _refreshRequestIdKey),
      ]);
    });
  }

  static String _newRequestId() {
    final random = math.Random.secure();
    final bytes = List<int>.generate(16, (_) => random.nextInt(256));
    bytes[6] = (bytes[6] & 0x0f) | 0x40;
    bytes[8] = (bytes[8] & 0x3f) | 0x80;
    final hex = bytes.map((value) => value.toRadixString(16).padLeft(2, '0')).join();
    return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
  }

  static final _guidPattern = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}
    if (value == null || value.isEmpty) return false;
    final parsed = DateTime.tryParse(value);
    return parsed != null && parsed.isAfter(DateTime.now());
  }
}
);

  static bool _isValidFutureTimestamp(String? value) {
    if (value == null || value.isEmpty) return false;
    final parsed = DateTime.tryParse(value);
    return parsed != null && parsed.isAfter(DateTime.now());
  }
}
