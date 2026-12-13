package com.kidguard.parent

import android.util.Base64
import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * Сквозное шифрование AES-256-CBC + HMAC-SHA256 (Encrypt-then-MAC).
 * Формат пакета: Base64(iv[16] || mac[32] || ciphertext[...]) — полностью совместим с KidGuard (C#).
 */
object Crypto {
    fun encrypt(plaintext: String, keyBase64: String): String {
        val key = Base64.decode(keyBase64, Base64.DEFAULT)
        val iv = ByteArray(16).also { SecureRandom().nextBytes(it) }
        val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
        cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), IvParameterSpec(iv))
        val ct = cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))

        val ivCt = ByteArray(16 + ct.size)
        System.arraycopy(iv, 0, ivCt, 0, 16)
        System.arraycopy(ct, 0, ivCt, 16, ct.size)

        val mac = Mac.getInstance("HmacSHA256").run {
            init(SecretKeySpec(key, "HmacSHA256"))
            doFinal(ivCt)
        }
        val all = ByteArray(16 + 32 + ct.size)
        System.arraycopy(iv, 0, all, 0, 16)
        System.arraycopy(mac, 0, all, 16, 32)
        System.arraycopy(ct, 0, all, 48, ct.size)
        return Base64.encodeToString(all, Base64.NO_WRAP)
    }

    fun decrypt(envelopeBase64: String, keyBase64: String): String {
        val key = Base64.decode(keyBase64, Base64.DEFAULT)
        val all = Base64.decode(envelopeBase64, Base64.DEFAULT)
        require(all.size >= 64) { "Слишком короткий пакет" }
        val iv = all.copyOfRange(0, 16)
        val mac = all.copyOfRange(16, 48)
        val ct = all.copyOfRange(48, all.size)

        val ivCt = ByteArray(16 + ct.size)
        System.arraycopy(iv, 0, ivCt, 0, 16)
        System.arraycopy(ct, 0, ivCt, 16, ct.size)

        val calc = Mac.getInstance("HmacSHA256").run {
            init(SecretKeySpec(key, "HmacSHA256"))
            doFinal(ivCt)
        }
        require(MessageDigest.isEqual(mac, calc)) { "Ошибка проверки подлинности пакета" }

        val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
        cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(key, "AES"), IvParameterSpec(iv))
        return String(cipher.doFinal(ct), Charsets.UTF_8)
    }
}
