import 'dart:convert';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:eduplatform_student/offline_device_proof.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('OfflineLicenseDeviceProofFactory', () {
    const studentId = '11111111-2222-3333-4444-555555555555';
    const entitlementId = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee';
    final publicKey = List<int>.generate(91, (index) => index);

    test('builds backend-compatible canonical payload and request body', () async {
      final provider = _FakeKeyProvider(publicKey);
      final factory = OfflineLicenseDeviceProofFactory(
        keyProvider: provider,
        secureRandom: Random(7),
        clock: () => DateTime.utc(2026, 12, 31, 0, 0, 0),
      );

      final proof = await factory.create(
        studentId: studentId,
        entitlementId: entitlementId,
      );

      final nonce = base64Decode(proof.nonce);
      expect(nonce, hasLength(32));
      final deviceId = sha256.convert(publicKey).toString().toUpperCase();
      final canonical = <String>[
        'EduPlatform.OfflineLicense.v1',
        studentId,
        entitlementId,
        deviceId,
        proof.nonce,
        '1798675200000',
      ].join('\n');
      expect(utf8.decode(provider.signedMessage!), canonical);
      expect(proof.timestampUnixMs, 1798675200000);
      expect(base64Decode(proof.devicePublicKey), publicKey);
      expect(base64Decode(proof.signature), provider.signature);
      expect(proof.toJson().keys, containsAll(<String>[
        'entitlementId',
        'devicePublicKey',
        'nonce',
        'timestampUnixMs',
        'signature',
      ]));
    });

    test('rejects malformed account identifiers before touching the key', () async {
      final provider = _FakeKeyProvider(publicKey);
      final factory = OfflineLicenseDeviceProofFactory(keyProvider: provider);

      await expectLater(
        factory.create(studentId: 'not-a-guid', entitlementId: entitlementId),
        throwsA(isA<FormatException>()),
      );
      expect(provider.signedMessage, isNull);
    });

    test('rejects invalid public-key length', () async {
      final provider = _FakeKeyProvider(<int>[1, 2, 3]);
      final factory = OfflineLicenseDeviceProofFactory(keyProvider: provider);

      await expectLater(
        factory.create(studentId: studentId, entitlementId: entitlementId),
        throwsA(isA<FormatException>()),
      );
      expect(provider.signedMessage, isNull);
    });
  });
}

class _FakeKeyProvider implements OfflineDeviceKeyProvider {
  _FakeKeyProvider(this.publicKey);

  final List<int> publicKey;
  final List<int> signature = List<int>.generate(70, (index) => index + 1);
  List<int>? signedMessage;

  @override
  Future<List<int>> getPublicKeySpki() async => publicKey;

  @override
  Future<List<int>> sign(List<int> message) async {
    signedMessage = message;
    return signature;
  }
}
