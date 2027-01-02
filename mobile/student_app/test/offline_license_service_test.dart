import 'dart:convert';

import 'package:eduplatform_student/api_client.dart';
import 'package:eduplatform_student/auth_session.dart';
import 'package:eduplatform_student/offline_device_proof.dart';
import 'package:eduplatform_student/offline_license_service.dart';
import 'package:http/http.dart' as http;
import 'package:flutter_test/flutter_test.dart';

class _EmptyCredentialStorage implements StudentCredentialStorage {
  @override
  Future<String?> read({required String key}) async => null;
  @override
  Future<void> write({required String key, required String value}) async {}
  @override
  Future<void> delete({required String key}) async {}
}

class _MemoryLicenseStorage implements OfflineMediaLicenseStorage {
  final values = <String, String>{};
  @override
  Future<void> write(String entitlementId, String json) async {
    values[entitlementId] = json;
  }
  @override
  Future<String?> read(String entitlementId) async => values[entitlementId];
  @override
  Future<void> delete(String entitlementId) async {
    values.remove(entitlementId);
  }
}

class _UnusedProofProvider implements OfflineDeviceKeyProvider {
  @override
  Future<List<int>> getPublicKeySpki() async => <int>[1];
  @override
  Future<List<int>> sign(List<int> message) async => <int>[1];
}

void main() {
  group('Offline grant local storage gate', () {
    const entitlement = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee';
    const device = 'AABBCCDD00000000000000000000000000000000000000000000000000000000';
    final now = DateTime.utc(2026, 12, 31);
    final storage = _MemoryLicenseStorage();
    late StudentOfflineLicenseService service;

    setUp(() {
      storage.values.clear();
      final session = StudentAuthSession.forTesting(
        storage: _EmptyCredentialStorage(),
        client: http.Client(),
      );
      service = StudentOfflineLicenseService(
        apiClient: StudentApiClient(session: session, client: http.Client()),
        proofFactory: OfflineLicenseDeviceProofFactory(keyProvider: _UnusedProofProvider()),
        studentAccountId: () async => null,
        apiBaseUri: Uri.parse('https://localhost:5001'),
        licenseStorage: storage,
      );
    });

    String grantJson(DateTime expiry, {String deviceId = device}) => jsonEncode({
      'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
      'licenseToken': 'secret',
      'deviceId': deviceId,
      'issuedAt': now.toIso8601String(),
      'expiresAt': expiry.toIso8601String(),
    });

    test('loads unexpired grant only for matching device fingerprint', () async {
      storage.values[entitlement] = grantJson(now.add(const Duration(days: 2)));
      expect(await service.loadValidOfflineGrant(
        entitlementId: entitlement, expectedDeviceId: device, now: now,
      ), isNotNull);
      expect(await service.loadValidOfflineGrant(
        entitlementId: entitlement, expectedDeviceId: 'BBCCDDEE00000000000000000000000000000000000000000000000000000000', now: now,
      ), isNull);
      expect(storage.values, isEmpty);
    });

    test('deletes expired or malformed cached grant', () async {
      storage.values[entitlement] = grantJson(now);
      expect(await service.loadValidOfflineGrant(
        entitlementId: entitlement, expectedDeviceId: device, now: now,
      ), isNull);
      expect(storage.values, isEmpty);
      storage.values[entitlement] = '{bad-json';
      expect(await service.loadValidOfflineGrant(
        entitlementId: entitlement, expectedDeviceId: device, now: now,
      ), isNull);
      expect(storage.values, isEmpty);
    });
  });

  group('OfflineMediaLicenseGrant', () {
    final issued = DateTime.utc(2026, 12, 31);
    final expires = issued.add(const Duration(days: 180));

    test('parses valid server grant fields', () {
      final grant = OfflineMediaLicenseGrant.fromJson({
        'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
        'licenseToken': 'opaque-secret-token',
        'deviceId': 'AABBCCDD00000000000000000000000000000000000000000000000000000000',
        'issuedAt': issued.toIso8601String(),
        'expiresAt': expires.toIso8601String(),
      });

      expect(grant.licenseId, 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee');
      expect(grant.licenseToken, 'opaque-secret-token');
      expect(grant.expiresAt.difference(grant.issuedAt), const Duration(days: 180));
    });

    test('rejects missing token and invalid validity interval', () {
      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
          'deviceId': 'AABBCC'.padRight(64, '0'),
          'issuedAt': issued.toIso8601String(),
          'expiresAt': expires.toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
          'licenseToken': 'token',
          'deviceId': 'AABBCC'.padRight(64, '0'),
          'issuedAt': expires.toIso8601String(),
          'expiresAt': issued.toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
          'licenseToken': 'token',
          'deviceId': 'AABBCCDD00000000000000000000000000000000000000000000000000000000',
          'issuedAt': issued.toIso8601String(),
          'expiresAt': issued.add(const Duration(days: 181)).toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'not-a-guid',
          'licenseToken': 'token',
          'deviceId': 'AABBCCDD00000000000000000000000000000000000000000000000000000000',
          'issuedAt': issued.toIso8601String(),
          'expiresAt': expires.toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
          'licenseToken': 'token',
          'deviceId': 'not-a-fingerprint',
          'issuedAt': issued.toIso8601String(),
          'expiresAt': expires.toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 123,
          'licenseToken': 'token',
          'deviceId': 'AABBCCDD00000000000000000000000000000000000000000000000000000000',
          'issuedAt': issued.toIso8601String(),
          'expiresAt': expires.toIso8601String(),
        }),
        throwsFormatException,
      );
    });
  });
}
