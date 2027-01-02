package ir.edupplatform.student

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import android.util.Base64

class MainActivity : FlutterActivity() {
    private val channelName = "ir.edupplatform/offline_device_key"
    private val keyAlias = "edupplatform.offline-license.p256.v1"

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, channelName)
            .setMethodCallHandler { call, result ->
                try {
                    when (call.method) {
                        "getOrCreateP256PublicKey" -> {
                            val publicKey = getOrCreateKeyPair().public.encoded
                            result.success(Base64.encodeToString(publicKey, Base64.NO_WRAP))
                        }
                        "signP256Sha256" -> {
                            val message = call.argument<String>("messageBase64")
                                ?: throw IllegalArgumentException("messageBase64 is required")
                            val bytes = Base64.decode(message, Base64.NO_WRAP)
                            val keyStore = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
                            val privateKey = keyStore.getKey(keyAlias, null) as? java.security.PrivateKey
                                ?: throw IllegalStateException("Device signing key is unavailable")
                            val signer = Signature.getInstance("SHA256withECDSA")
                            signer.initSign(privateKey)
                            signer.update(bytes)
                            result.success(Base64.encodeToString(signer.sign(), Base64.NO_WRAP))
                        }
                        else -> result.notImplemented()
                    }
                } catch (exception: Exception) {
                    result.error("DEVICE_KEY_ERROR", exception.message ?: "Android Keystore operation failed", null)
                }
            }
    }

    private fun getOrCreateKeyPair(): java.security.KeyPair {
        val keyStore = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        val existing = keyStore.getCertificate(keyAlias)
        if (existing != null) {
            val privateKey = keyStore.getKey(keyAlias, null) as java.security.PrivateKey
            return java.security.KeyPair(existing.publicKey, privateKey)
        }

        val generator = KeyPairGenerator.getInstance(
            KeyProperties.KEY_ALGORITHM_EC,
            "AndroidKeyStore"
        )
        generator.initialize(
            KeyGenParameterSpec.Builder(
                keyAlias,
                KeyProperties.PURPOSE_SIGN or KeyProperties.PURPOSE_VERIFY
            )
                .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
                .setDigests(KeyProperties.DIGEST_SHA256)
                .setUserAuthenticationRequired(false)
                .build()
        )
        return generator.generateKeyPair()
    }
}
