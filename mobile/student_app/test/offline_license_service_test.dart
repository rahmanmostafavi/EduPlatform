import 'package:eduplatform_student/offline_license_service.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('OfflineMediaLicenseGrant', () {
    final issued = DateTime.utc(2026, 12, 31);
    final expires = issued.add(const Duration(days: 180));

    test('parses valid server grant fields', () {
      final grant = OfflineMediaLicenseGrant.fromJson({
        'licenseId': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
        'licenseToken': 'opaque-secret-token',
        'deviceId': 'AABBCC',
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
          'licenseId': 'id',
          'deviceId': 'device',
          'issuedAt': issued.toIso8601String(),
          'expiresAt': expires.toIso8601String(),
        }),
        throwsFormatException,
      );

      expect(
        () => OfflineMediaLicenseGrant.fromJson({
          'licenseId': 'id',
          'licenseToken': 'token',
          'deviceId': 'device',
          'issuedAt': expires.toIso8601String(),
          'expiresAt': issued.toIso8601String(),
        }),
        throwsFormatException,
      );
    });
  });
}
