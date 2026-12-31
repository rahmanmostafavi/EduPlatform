import 'dart:convert';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:flutter/services.dart';

/// Platform boundary for a non-exportable P-256 private key.
///
/// The Android implementation must create the key in Android Keystore and
/// return the public key as DER SubjectPublicKeyInfo (SPKI). Private key bytes
/// must never cross this channel.
abstract interface class OfflineDeviceKeyProvider {
  Future<List<int>> getPublicKeySpki();
  Future<List<int>> sign(List<int> message);
}

/// Method-channel adapter implemented by the Android host application.
class AndroidKeystoreDeviceKeyProvider implements OfflineDeviceKeyProvider {
  AndroidKeystoreDeviceKeyProvider({
    MethodChannel channel = const MethodChannel('ir.edupplatform/offline_device_key'),
  }) : _channel = channel;

  final MethodChannel _channel;

  @override
  Future<List<int>> getPublicKeySpki() async {
    final encoded = await _channel.invokeMethod<String>('getOrCreateP256PublicKey');
    if (encoded == null || encoded.isEmpty) {
      throw const FormatException('Android Keystore returned an empty public key.');
    }
    return base64Decode(encoded);
  }

  @override
  Future<List<int>> sign(List<int> message) async {
    final encoded = await _channel.invokeMethod<String>(
      'signP256Sha256',
      <String, Object>{'messageBase64': base64Encode(message)},
    );
    if (encoded == null || encoded.isEmpty) {
      throw const FormatException('Android Keystore returned an empty signature.');
    }
    return base64Decode(encoded);
  }
}

/// Request body for POST /api/v1/media/offline-licenses/ .
class OfflineLicenseDeviceProof {
  const OfflineLicenseDeviceProof({
    required this.entitlementId,
    required this.devicePublicKey,
    required this.nonce,
    required this.timestampUnixMs,
    required this.signature,
  });

  final String entitlementId;
  final String devicePublicKey;
  final String nonce;
  final int timestampUnixMs;
  final String signature;

  Map<String, Object> toJson() => <String, Object>{
        'entitlementId': entitlementId,
        'devicePublicKey': devicePublicKey,
        'nonce': nonce,
        'timestampUnixMs': timestampUnixMs,
        'signature': signature,
      };
}

/// Creates the exact canonical payload expected by the API and signs it with
/// the Android Keystore key. The student ID must come from the authenticated
/// account context, never from an untrusted UI field.
class OfflineLicenseDeviceProofFactory {
  OfflineLicenseDeviceProofFactory({
    required OfflineDeviceKeyProvider keyProvider,
    Random? secureRandom,
    DateTime Function()? clock,
  })  : _keyProvider = keyProvider,
        _secureRandom = secureRandom ?? Random.secure(),
        _clock = clock ?? DateTime.now;

  final OfflineDeviceKeyProvider _keyProvider;
  final Random _secureRandom;
  final DateTime Function() _clock;

  Future<String> deviceFingerprint() async =>\n      sha256.convert(await _keyProvider.getPublicKeySpki()).toString().toUpperCase();\n\n  Future<OfflineLicenseDeviceProof> create({
    required String studentId,
    required String entitlementId,
  }) async {
    final student = _canonicalGuid(studentId);
    final entitlement = _canonicalGuid(entitlementId);
    final publicKey = await _keyProvider.getPublicKeySpki();
    if (publicKey.length < 64 || publicKey.length > 512) {
      throw const FormatException('Android Keystore public key length is invalid.');
    }

    final nonceBytes = List<int>.generate(32, (_) => _secureRandom.nextInt(256));
    final nonce = base64Encode(nonceBytes);
    final timestamp = _clock().toUtc().millisecondsSinceEpoch;
    final publicKeyHash = sha256.convert(publicKey).toString().toUpperCase();
    final canonical = <String>[
      'EduPlatform.OfflineLicense.v1',
      student,
      entitlement,
      publicKeyHash,
      nonce,
      timestamp.toString(),
    ].join('\n');

    final signature = await _keyProvider.sign(utf8.encode(canonical));
    if (signature.length < 64 || signature.length > 80) {
      throw const FormatException('Android Keystore signature length is invalid.');
    }

    return OfflineLicenseDeviceProof(
      entitlementId: entitlement,
      devicePublicKey: base64Encode(publicKey),
      nonce: nonce,
      timestampUnixMs: timestamp,
      signature: base64Encode(signature),
    );
  }

  static String _canonicalGuid(String value) {
    final normalized = value.toLowerCase();
    final guid = RegExp(
      r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
    );
    if (!guid.hasMatch(normalized)) {
      throw const FormatException('A canonical account or entitlement ID is required.');
    }
    return normalized;
  }
}
