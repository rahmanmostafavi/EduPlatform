import 'dart:convert';

import 'package:http/http.dart' as http;

import 'api_client.dart';
import 'auth_session.dart';
import 'offline_device_proof.dart';

/// Typed server grant; the license token is a bearer secret and must be stored
/// only in encrypted storage and never logged or exposed to UI diagnostics.
class OfflineMediaLicenseGrant {
  const OfflineMediaLicenseGrant({
    required this.licenseId,
    required this.licenseToken,
    required this.deviceId,
    required this.issuedAt,
    required this.expiresAt,
  });

  final String licenseId;
  final String licenseToken;
  final String deviceId;
  final DateTime issuedAt;
  final DateTime expiresAt;

  factory OfflineMediaLicenseGrant.fromJson(Map<String, dynamic> json) {
    final licenseId = json['licenseId'] as String?;
    final licenseToken = json['licenseToken'] as String?;
    final deviceId = json['deviceId'] as String?;
    final issuedAt = DateTime.tryParse(json['issuedAt'] as String? ?? '');
    final expiresAt = DateTime.tryParse(json['expiresAt'] as String? ?? '');
    if (licenseId == null ||
        licenseToken == null ||
        licenseToken.isEmpty ||
        deviceId == null ||
        issuedAt == null ||
        expiresAt == null ||
        !expiresAt.isAfter(issuedAt)) {
      throw const FormatException('پاسخ مجوز آفلاین سرور نامعتبر است.');
    }
    return OfflineMediaLicenseGrant(
      licenseId: licenseId,
      licenseToken: licenseToken,
      deviceId: deviceId,
      issuedAt: issuedAt,
      expiresAt: expiresAt,
    );
  }
}

class OfflineLicenseIssuanceException implements Exception {
  const OfflineLicenseIssuanceException(this.message, {this.statusCode});
  final String message;
  final int? statusCode;
  @override
  String toString() => message;
}

/// Creates a device-bound proof and requests an offline playback license.
class StudentOfflineLicenseService {
  StudentOfflineLicenseService({
    required StudentApiClient apiClient,
    required OfflineLicenseDeviceProofFactory proofFactory,
    required Future<String?> Function() studentAccountId,
    required Uri apiBaseUri,
  })  : _apiClient = apiClient,
        _proofFactory = proofFactory,
        _studentAccountId = studentAccountId,
        _apiBaseUri = apiBaseUri;

  final StudentApiClient _apiClient;
  final OfflineLicenseDeviceProofFactory _proofFactory;
  final Future<String?> Function() _studentAccountId;
  final Uri _apiBaseUri;

  factory StudentOfflineLicenseService.forAndroid({
    StudentApiClient? apiClient,
    StudentAuthSession? session,
    Uri? apiBaseUri,
  }) {
    final activeSession = session ?? StudentAuthSession.instance;
    return StudentOfflineLicenseService(
      apiClient: apiClient ?? StudentApiClient(session: activeSession),
      proofFactory: OfflineLicenseDeviceProofFactory(
        keyProvider: AndroidKeystoreDeviceKeyProvider(),
      ),
      studentAccountId: activeSession.studentAccountId,
      apiBaseUri: apiBaseUri ??
          Uri.parse(const String.fromEnvironment(
            'EDUPLATFORM_API_URL',
            defaultValue: 'https://localhost:5001',
          )),
    );
  }

  Future<OfflineMediaLicenseGrant> issueOrRenew(String entitlementId) async {
    final accountId = await _studentAccountId();
    if (accountId == null || accountId.isEmpty) {
      throw const StudentAuthenticationRequiredException();
    }
    final proof = await _proofFactory.create(
      studentId: accountId,
      entitlementId: entitlementId,
    );
    final response = await _apiClient.post(
      _apiBaseUri.resolve('/api/v1/media/offline-licenses/'),
      headers: {'Content-Type': 'application/json'},
      body: jsonEncode(proof.toJson()),
    );
    if (response.statusCode == 200) {
      return OfflineMediaLicenseGrant.fromJson(
        jsonDecode(response.body) as Map<String, dynamic>,
      );
    }
    if (response.statusCode == 401) {
      throw const StudentAuthenticationRequiredException();
    }
    if (response.statusCode == 409) {
      throw const OfflineLicenseIssuanceException(
        'دسترسی دوره، وضعیت دستگاه یا سیاست دو دستگاه اجازه صدور مجوز را نمی‌دهد.',
        statusCode: 409,
      );
    }
    if (response.statusCode == 400) {
      throw const OfflineLicenseIssuanceException(
        'اثبات امنیتی دستگاه نامعتبر یا منقضی شده است.',
        statusCode: 400,
      );
    }
    throw OfflineLicenseIssuanceException(
      'صدور مجوز آفلاین انجام نشد (HTTP ${response.statusCode}).',
      statusCode: response.statusCode,
    );
  }
}
