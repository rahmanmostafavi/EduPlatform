import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

const _apiBaseUrl = String.fromEnvironment(
  'EDUPLATFORM_API_URL',
  defaultValue: 'https://localhost:5001',
);

abstract interface class StudentSessionStore {
  Future<bool> hasSession();
  Future<void> logout();
}

class StudentAuthSession implements StudentSessionStore {
  StudentAuthSession._();

  static final StudentAuthSession instance = StudentAuthSession._();
  static const FlutterSecureStorage _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(encryptedSharedPreferences: true),
  );

  static const _sessionIdKey = 'student.session_id';
  static const _refreshTokenKey = 'student.refresh_token';
  static const _refreshExpiresAtKey = 'student.refresh_expires_at';
  static const _accessTokenKey = 'student.access_token';
  static const _accessExpiresAtKey = 'student.access_expires_at';

  Future<String?>? _refreshInFlight;

  Future<void> saveFromSignIn(Map<String, dynamic> response) async {
    final sessionId = response['sessionId'] as String?;
    final refreshToken = response['refreshToken'] as String?;
    final accessToken = response['accessToken'] as String?;
    final refreshExpiresAt = response['refreshTokenExpiresAt'] as String?;
    final accessExpiresAt = response['accessTokenExpiresAt'] as String?;
    if (sessionId == null ||
        refreshToken == null ||
        accessToken == null ||
        refreshExpiresAt == null ||
        accessExpiresAt == null) {
      throw const FormatException('پاسخ نشست سرور ناقص است.');
    }

    await _storage.write(key: _sessionIdKey, value: sessionId);
    await _storage.write(key: _refreshTokenKey, value: refreshToken);
    await _storage.write(key: _refreshExpiresAtKey, value: refreshExpiresAt);
    await _storage.write(key: _accessTokenKey, value: accessToken);
    await _storage.write(key: _accessExpiresAtKey, value: accessExpiresAt);
  }

  Future<bool> hasSession() async {
    final refreshToken = await _storage.read(key: _refreshTokenKey);
    final expiry = await _storage.read(key: _refreshExpiresAtKey);
    if (refreshToken == null || expiry == null) return false;
    final expiresAt = DateTime.tryParse(expiry);
    return expiresAt != null && expiresAt.isAfter(DateTime.now());
  }

  Future<String?> validAccessToken() async {
    final token = await _storage.read(key: _accessTokenKey);
    final expiry = await _storage.read(key: _accessExpiresAtKey);
    final expiresAt = expiry == null ? null : DateTime.tryParse(expiry);
    if (token != null &&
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
    final refreshToken = await _storage.read(key: _refreshTokenKey);
    if (refreshToken == null) return null;
    try {
      final response = await http
          .post(
            Uri.parse('$_apiBaseUrl/api/v1/identity/session/refresh'),
            headers: {'Content-Type': 'application/json'},
            body: jsonEncode({'refreshToken': refreshToken}),
          )
          .timeout(const Duration(seconds: 20));
      if (response.statusCode == 401) {
        await clear();
        return null;
      }
      if (response.statusCode != 200) return null;

      final data = jsonDecode(response.body) as Map<String, dynamic>;
      final sessionId = data['sessionId'] as String?;
      final rotated = data['refreshToken'] as String?;
      final access = data['accessToken'] as String?;
      final refreshExpiry = data['refreshTokenExpiresAt'] as String?;
      final accessExpiry = data['accessTokenExpiresAt'] as String?;
      if (sessionId == null ||
          rotated == null ||
          access == null ||
          refreshExpiry == null ||
          accessExpiry == null) {
        return null;
      }

      await _storage.write(key: _sessionIdKey, value: sessionId);
      await _storage.write(key: _refreshTokenKey, value: rotated);
      await _storage.write(key: _refreshExpiresAtKey, value: refreshExpiry);
      await _storage.write(key: _accessTokenKey, value: access);
      await _storage.write(key: _accessExpiresAtKey, value: accessExpiry);
      return access;
    } catch (_) {
      // Keep credentials after transient network failures for a later retry.
      return null;
    }
  }

  Future<void> logout() async {
    final token = await _storage.read(key: _refreshTokenKey);
    if (token != null) {
      try {
        await http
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
    await Future.wait([
      _storage.delete(key: _sessionIdKey),
      _storage.delete(key: _refreshTokenKey),
      _storage.delete(key: _refreshExpiresAtKey),
      _storage.delete(key: _accessTokenKey),
      _storage.delete(key: _accessExpiresAtKey),
    ]);
  }
}
