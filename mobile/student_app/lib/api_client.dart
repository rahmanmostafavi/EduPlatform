import 'dart:convert';

import 'dart:convert';

import 'package:http/http.dart' as http;

import 'auth_session.dart';

/// Sends API requests with the current student access token.
///
/// Requests are not automatically replayed after a 401 response. This avoids
/// accidentally repeating non-idempotent operations such as purchases or
/// question submissions. Callers can decide whether a retry is safe.
class StudentApiClient {
  StudentApiClient({
    StudentAuthSession? session,
    http.Client? client,
  })  : _session = session ?? StudentAuthSession.instance,
        _client = client ?? http.Client();

  final StudentAuthSession _session;
  final http.Client _client;

  Future<Map<String, String>> _headers(
    Map<String, String>? headers,
  ) async {
    final token = await _session.validAccessToken();
    if (token == null) {
      throw const StudentAuthenticationRequiredException();
    }
    return {
      ...?headers,
      'Accept': 'application/json',
      'Authorization': 'Bearer $token',
    };
  }

  Future<http.Response> get(
    Uri uri, {
    Map<String, String>? headers,
  }) async {
    return _client
        .get(uri, headers: await _headers(headers))
        .timeout(const Duration(seconds: 25));
  }

  Future<http.Response> post(
    Uri uri, {
    Map<String, String>? headers,
    Object? body,
    Encoding? encoding,
  }) async {
    return _client
        .post(
          uri,
          headers: await _headers(headers),
          body: body,
          encoding: encoding,
        )
        .timeout(const Duration(seconds: 25));
  }

  void close() => _client.close();
}

class StudentAuthenticationRequiredException implements Exception {
  const StudentAuthenticationRequiredException();

  @override
  String toString() => 'An active student session is required.';
}
