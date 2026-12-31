import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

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
    final validLicenseId = licenseId != null &&
        RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}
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

abstract interface class OfflineMediaLicenseStorage {
  Future<void> write(String entitlementId, String json);
  Future<String?> read(String entitlementId);
  Future<void> delete(String entitlementId);
}

/// Persists offline license bearer tokens in Android encrypted preferences.
class AndroidSecureOfflineMediaLicenseStorage implements OfflineMediaLicenseStorage {
  AndroidSecureOfflineMediaLicenseStorage()
      : _storage = const FlutterSecureStorage(
          aOptions: AndroidOptions(encryptedSharedPreferences: true),
        );

  final FlutterSecureStorage _storage;

  String _key(String entitlementId) => 'offline.media.license.$entitlementId';

  @override
  Future<void> write(String entitlementId, String json) =>
      _storage.write(key: _key(entitlementId), value: json);

  @override
  Future<String?> read(String entitlementId) => _storage.read(key: _key(entitlementId));

  @override
  Future<void> delete(String entitlementId) => _storage.delete(key: _key(entitlementId));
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
    OfflineMediaLicenseStorage? licenseStorage,
  })  : _apiClient = apiClient,
        _proofFactory = proofFactory,
        _studentAccountId = studentAccountId,
        _apiBaseUri = apiBaseUri,
        _licenseStorage = licenseStorage;

  final StudentApiClient _apiClient;
  final OfflineLicenseDeviceProofFactory _proofFactory;
  final Future<String?> Function() _studentAccountId;
  final Uri _apiBaseUri;
  final OfflineMediaLicenseStorage? _licenseStorage;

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
      licenseStorage: AndroidSecureOfflineMediaLicenseStorage(),
      apiBaseUri: apiBaseUri ??
          Uri.parse(const String.fromEnvironment(
            'EDUPLATFORM_API_URL',
            defaultValue: 'https://localhost:5001',
          )),
    );
  }

  /// Returns only an unexpired grant belonging to the current device identity.
  Future<OfflineMediaLicenseGrant?> loadValidOfflineGrant({
    required String entitlementId,
    required String expectedDeviceId,
    DateTime? now,
  }) async {
    final storage = _licenseStorage;
    if (storage == null) return null;
    final raw = await storage.read(entitlementId);
    if (raw == null) return null;
    try {
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(raw) as Map<String, dynamic>,
      );
      if (grant.deviceId != expectedDeviceId ||
          !grant.expiresAt.isAfter(now ?? DateTime.now())) {
        await storage.delete(entitlementId);
        return null;
      }
      return grant;
    } on FormatException {
      await storage.delete(entitlementId);
      return null;
    } on TypeError {
      await storage.delete(entitlementId);
      return null;
    }
  }

  Future<OfflineMediaLicenseGrant?> loadValidGrantForCurrentDevice(String entitlementId, {DateTime? now}) async =>
      loadValidOfflineGrant(
        entitlementId: entitlementId,
        expectedDeviceId: await _proofFactory.deviceFingerprint(),
        now: now,
      );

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
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(response.body) as Map<String, dynamic>,
      );
      final storage = _licenseStorage;
      if (storage != null) {
        await storage.write(entitlementId, jsonEncode({
          'licenseId': grant.licenseId,
          'licenseToken': grant.licenseToken,
          'deviceId': grant.deviceId,
          'issuedAt': grant.issuedAt.toIso8601String(),
          'expiresAt': grant.expiresAt.toIso8601String(),
        }));
      }
      return grant;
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
)
            .hasMatch(licenseId);
    final validDeviceId = deviceId != null &&
        RegExp(r'^[0-9a-fA-F]{64}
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

abstract interface class OfflineMediaLicenseStorage {
  Future<void> write(String entitlementId, String json);
  Future<String?> read(String entitlementId);
  Future<void> delete(String entitlementId);
}

/// Persists offline license bearer tokens in Android encrypted preferences.
class AndroidSecureOfflineMediaLicenseStorage implements OfflineMediaLicenseStorage {
  AndroidSecureOfflineMediaLicenseStorage()
      : _storage = const FlutterSecureStorage(
          aOptions: AndroidOptions(encryptedSharedPreferences: true),
        );

  final FlutterSecureStorage _storage;

  String _key(String entitlementId) => 'offline.media.license.$entitlementId';

  @override
  Future<void> write(String entitlementId, String json) =>
      _storage.write(key: _key(entitlementId), value: json);

  @override
  Future<String?> read(String entitlementId) => _storage.read(key: _key(entitlementId));

  @override
  Future<void> delete(String entitlementId) => _storage.delete(key: _key(entitlementId));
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
    OfflineMediaLicenseStorage? licenseStorage,
  })  : _apiClient = apiClient,
        _proofFactory = proofFactory,
        _studentAccountId = studentAccountId,
        _apiBaseUri = apiBaseUri,
        _licenseStorage = licenseStorage;

  final StudentApiClient _apiClient;
  final OfflineLicenseDeviceProofFactory _proofFactory;
  final Future<String?> Function() _studentAccountId;
  final Uri _apiBaseUri;
  final OfflineMediaLicenseStorage? _licenseStorage;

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
      licenseStorage: AndroidSecureOfflineMediaLicenseStorage(),
      apiBaseUri: apiBaseUri ??
          Uri.parse(const String.fromEnvironment(
            'EDUPLATFORM_API_URL',
            defaultValue: 'https://localhost:5001',
          )),
    );
  }

  /// Returns only an unexpired grant belonging to the current device identity.
  Future<OfflineMediaLicenseGrant?> loadValidOfflineGrant({
    required String entitlementId,
    required String expectedDeviceId,
    DateTime? now,
  }) async {
    final storage = _licenseStorage;
    if (storage == null) return null;
    final raw = await storage.read(entitlementId);
    if (raw == null) return null;
    try {
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(raw) as Map<String, dynamic>,
      );
      if (grant.deviceId != expectedDeviceId ||
          !grant.expiresAt.isAfter(now ?? DateTime.now())) {
        await storage.delete(entitlementId);
        return null;
      }
      return grant;
    } on FormatException {
      await storage.delete(entitlementId);
      return null;
    } on TypeError {
      await storage.delete(entitlementId);
      return null;
    }
  }

  Future<OfflineMediaLicenseGrant?> loadValidGrantForCurrentDevice(String entitlementId, {DateTime? now}) async =>
      loadValidOfflineGrant(
        entitlementId: entitlementId,
        expectedDeviceId: await _proofFactory.deviceFingerprint(),
        now: now,
      );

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
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(response.body) as Map<String, dynamic>,
      );
      final storage = _licenseStorage;
      if (storage != null) {
        await storage.write(entitlementId, jsonEncode({
          'licenseId': grant.licenseId,
          'licenseToken': grant.licenseToken,
          'deviceId': grant.deviceId,
          'issuedAt': grant.issuedAt.toIso8601String(),
          'expiresAt': grant.expiresAt.toIso8601String(),
        }));
      }
      return grant;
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
).hasMatch(deviceId);
    if (!validLicenseId ||
        licenseToken == null ||
        licenseToken.isEmpty ||
        !validDeviceId ||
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

abstract interface class OfflineMediaLicenseStorage {
  Future<void> write(String entitlementId, String json);
  Future<String?> read(String entitlementId);
  Future<void> delete(String entitlementId);
}

/// Persists offline license bearer tokens in Android encrypted preferences.
class AndroidSecureOfflineMediaLicenseStorage implements OfflineMediaLicenseStorage {
  AndroidSecureOfflineMediaLicenseStorage()
      : _storage = const FlutterSecureStorage(
          aOptions: AndroidOptions(encryptedSharedPreferences: true),
        );

  final FlutterSecureStorage _storage;

  String _key(String entitlementId) => 'offline.media.license.$entitlementId';

  @override
  Future<void> write(String entitlementId, String json) =>
      _storage.write(key: _key(entitlementId), value: json);

  @override
  Future<String?> read(String entitlementId) => _storage.read(key: _key(entitlementId));

  @override
  Future<void> delete(String entitlementId) => _storage.delete(key: _key(entitlementId));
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
    OfflineMediaLicenseStorage? licenseStorage,
  })  : _apiClient = apiClient,
        _proofFactory = proofFactory,
        _studentAccountId = studentAccountId,
        _apiBaseUri = apiBaseUri,
        _licenseStorage = licenseStorage;

  final StudentApiClient _apiClient;
  final OfflineLicenseDeviceProofFactory _proofFactory;
  final Future<String?> Function() _studentAccountId;
  final Uri _apiBaseUri;
  final OfflineMediaLicenseStorage? _licenseStorage;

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
      licenseStorage: AndroidSecureOfflineMediaLicenseStorage(),
      apiBaseUri: apiBaseUri ??
          Uri.parse(const String.fromEnvironment(
            'EDUPLATFORM_API_URL',
            defaultValue: 'https://localhost:5001',
          )),
    );
  }

  /// Returns only an unexpired grant belonging to the current device identity.
  Future<OfflineMediaLicenseGrant?> loadValidOfflineGrant({
    required String entitlementId,
    required String expectedDeviceId,
    DateTime? now,
  }) async {
    final storage = _licenseStorage;
    if (storage == null) return null;
    final raw = await storage.read(entitlementId);
    if (raw == null) return null;
    try {
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(raw) as Map<String, dynamic>,
      );
      if (grant.deviceId != expectedDeviceId ||
          !grant.expiresAt.isAfter(now ?? DateTime.now())) {
        await storage.delete(entitlementId);
        return null;
      }
      return grant;
    } on FormatException {
      await storage.delete(entitlementId);
      return null;
    } on TypeError {
      await storage.delete(entitlementId);
      return null;
    }
  }

  Future<OfflineMediaLicenseGrant?> loadValidGrantForCurrentDevice(String entitlementId, {DateTime? now}) async =>
      loadValidOfflineGrant(
        entitlementId: entitlementId,
        expectedDeviceId: await _proofFactory.deviceFingerprint(),
        now: now,
      );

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
      final grant = OfflineMediaLicenseGrant.fromJson(
        jsonDecode(response.body) as Map<String, dynamic>,
      );
      final storage = _licenseStorage;
      if (storage != null) {
        await storage.write(entitlementId, jsonEncode({
          'licenseId': grant.licenseId,
          'licenseToken': grant.licenseToken,
          'deviceId': grant.deviceId,
          'issuedAt': grant.issuedAt.toIso8601String(),
          'expiresAt': grant.expiresAt.toIso8601String(),
        }));
      }
      return grant;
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
