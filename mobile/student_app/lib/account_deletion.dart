import 'dart:convert';

import 'package:http/http.dart' as http;

import 'auth_session.dart';

const _deletionApiBaseUrl = String.fromEnvironment(
  'EDUPLATFORM_API_URL',
  defaultValue: 'https://localhost:5001',
);

/// Handles the authenticated, OTP-confirmed student account deletion flow.
///
/// Local credentials are erased only after the server confirms deletion with
/// HTTP 204. Offline media keys/licenses must be integrated with the platform
/// secure-storage implementation before protected offline playback is shipped.
class StudentAccountDeletionClient {
  StudentAccountDeletionClient({
    required StudentAuthSession session,
    http.Client? client,
    String? apiBaseUrl,
  })  : _session = session,
        _client = client ?? http.Client(),
        _apiBaseUrl = apiBaseUrl ?? _deletionApiBaseUrl;

  final StudentAuthSession _session;
  final http.Client _client;
  final String _apiBaseUrl;

  Future<void> requestConfirmationCode() async {
    final token = await _session.validAccessToken();
    if (token == null) throw const StudentDeletionAuthenticationException();
    final response = await _client
        .post(
          Uri.parse('$_apiBaseUrl/api/v1/identity/account/deletion/request-code'),
          headers: {'Accept': 'application/json', 'Authorization': 'Bearer $token'},
        )
        .timeout(const Duration(seconds: 20));
    if (response.statusCode != 202) {
      throw StudentAccountDeletionException(response.statusCode);
    }
  }

  Future<void> confirmDeletion(String code) async {
    final normalized = code.trim();
    if (!RegExp(r'^\\d{6}$').hasMatch(normalized)) {
      throw const FormatException('کد تأیید باید شش رقم باشد.');
    }
    final token = await _session.validAccessToken();
    if (token == null) throw const StudentDeletionAuthenticationException();
    final response = await _client
        .post(
          Uri.parse('$_apiBaseUrl/api/v1/identity/account/deletion/confirm'),
          headers: {
            'Accept': 'application/json',
            'Content-Type': 'application/json',
            'Authorization': 'Bearer $token',
          },
          body: jsonEncode({'code': normalized}),
        )
        .timeout(const Duration(seconds: 20));
    if (response.statusCode != 204) {
      throw StudentAccountDeletionException(response.statusCode);
    }
    await _session.clear();
  }

  void close() => _client.close();
}

class StudentDeletionAuthenticationException implements Exception {
  const StudentDeletionAuthenticationException();
}

class StudentAccountDeletionException implements Exception {
  const StudentAccountDeletionException(this.statusCode);
  final int statusCode;

  @override
  String toString() => 'Student account deletion failed (HTTP $statusCode).';
}
