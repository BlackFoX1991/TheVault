using Org.BouncyCastle.Crypto.Kems;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace TheVault.Security;

#pragma warning disable SYSLIB5006 // The native .NET 10 ML-KEM API is experimental.
internal abstract class PostQuantumKey : IDisposable
{
    private static MLKemAlgorithm KemAlgorithm => MLKemAlgorithm.MLKem768;
    private static MLDsaAlgorithm SignatureAlgorithm => MLDsaAlgorithm.MLDsa65;
    private static int KemPublicKeySize => KemAlgorithm.EncapsulationKeySizeInBytes;
    private static int KemSeedSize => KemAlgorithm.PrivateSeedSizeInBytes;
    private static bool UseNativeCrypto => MLKem.IsSupported && MLDsa.IsSupported;

    internal static int PublicKeySize => KemPublicKeySize + SignatureAlgorithm.PublicKeySizeInBytes;
    internal static int PrivateSeedSize => KemSeedSize + SignatureAlgorithm.PrivateSeedSizeInBytes;
    internal static int EncapsulationSize => KemAlgorithm.CiphertextSizeInBytes;
    internal static int SignatureSize => SignatureAlgorithm.SignatureSizeInBytes;

    internal static PostQuantumKey ImportPublicKeys(ReadOnlySpan<byte> keys) => UseNativeCrypto
        ? new NativeKey(MLKem.ImportEncapsulationKey(KemAlgorithm, keys[..KemPublicKeySize]), keys[KemPublicKeySize..], hasPrivateKey: false)
        : new ManagedKey(
            MLKemPublicKeyParameters.FromEncoding(ManagedKey.KemParameters, keys[..KemPublicKeySize].ToArray()),
            MLDsaPublicKeyParameters.FromEncoding(ManagedKey.SignatureParameters, keys[KemPublicKeySize..].ToArray()));

    internal static PostQuantumKey ImportPrivateSeeds(ReadOnlySpan<byte> seeds) => UseNativeCrypto
        ? new NativeKey(MLKem.ImportPrivateSeed(KemAlgorithm, seeds[..KemSeedSize]), seeds[KemSeedSize..], hasPrivateKey: true)
        : new ManagedKey(seeds);

    internal abstract void ExportPublicKeys(Span<byte> destination);
    internal abstract void ExportPrivateSeeds(Span<byte> destination);
    internal abstract void Encapsulate(out byte[] encapsulation, out byte[] secret);
    internal abstract byte[] Decapsulate(byte[] encapsulation);
    internal abstract byte[] Sign(byte[] message);
    internal abstract bool Verify(byte[] message, ReadOnlySpan<byte> signature);
    public abstract void Dispose();

    private sealed class NativeKey : PostQuantumKey
    {
        private readonly MLKem _kem;
        private readonly MLDsa _signature;

        internal NativeKey(MLKem kem, ReadOnlySpan<byte> signatureKey, bool hasPrivateKey)
        {
            _kem = kem;
            try
            {
                _signature = hasPrivateKey
                    ? MLDsa.ImportMLDsaPrivateSeed(SignatureAlgorithm, signatureKey)
                    : MLDsa.ImportMLDsaPublicKey(SignatureAlgorithm, signatureKey);
            }
            catch
            {
                _kem.Dispose();
                throw;
            }
        }

        internal override void ExportPublicKeys(Span<byte> destination)
        {
            _kem.ExportEncapsulationKey(destination[..KemPublicKeySize]);
            _signature.ExportMLDsaPublicKey(destination[KemPublicKeySize..]);
        }

        internal override void ExportPrivateSeeds(Span<byte> destination)
        {
            _kem.ExportPrivateSeed(destination[..KemSeedSize]);
            _signature.ExportMLDsaPrivateSeed(destination[KemSeedSize..]);
        }

        internal override void Encapsulate(out byte[] encapsulation, out byte[] secret) => _kem.Encapsulate(out encapsulation, out secret);
        internal override byte[] Decapsulate(byte[] encapsulation) => _kem.Decapsulate(encapsulation);
        internal override byte[] Sign(byte[] message) => _signature.SignData(message);
        internal override bool Verify(byte[] message, ReadOnlySpan<byte> signature) => _signature.VerifyData(message.AsSpan(), signature);

        public override void Dispose()
        {
            _kem.Dispose();
            _signature.Dispose();
        }
    }

    private sealed class ManagedKey : PostQuantumKey
    {
        internal static readonly MLKemParameters KemParameters = MLKemParameters.ml_kem_768;
        internal static readonly MLDsaParameters SignatureParameters = MLDsaParameters.ml_dsa_65;

        private readonly MLKemPublicKeyParameters _kemPublicKey;
        private readonly MLDsaPublicKeyParameters _signaturePublicKey;
        private MLKemPrivateKeyParameters? _kemPrivateKey;
        private MLDsaPrivateKeyParameters? _signaturePrivateKey;
        private readonly byte[]? _signatureSeed;

        internal ManagedKey(MLKemPublicKeyParameters kem, MLDsaPublicKeyParameters signature)
        {
            _kemPublicKey = kem;
            _signaturePublicKey = signature;
        }

        internal ManagedKey(ReadOnlySpan<byte> seeds)
        {
            byte[] kemSeed = seeds[..KemSeedSize].ToArray();
            try
            {
                _kemPrivateKey = MLKemPrivateKeyParameters.FromSeed(KemParameters, kemSeed);
                _kemPublicKey = _kemPrivateKey.GetPublicKey();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kemSeed);
            }

            // Bouncy Castle retains the ML-DSA seed array, so clear it when disposing the key.
            _signatureSeed = seeds[KemSeedSize..].ToArray();
            try
            {
                _signaturePrivateKey = MLDsaPrivateKeyParameters.FromSeed(SignatureParameters, _signatureSeed);
                _signaturePublicKey = _signaturePrivateKey.GetPublicKey();
            }
            catch
            {
                CryptographicOperations.ZeroMemory(_signatureSeed);
                throw;
            }
        }

        internal override void ExportPublicKeys(Span<byte> destination)
        {
            _kemPublicKey.GetEncoded().CopyTo(destination[..KemPublicKeySize]);
            _signaturePublicKey.GetEncoded().CopyTo(destination[KemPublicKeySize..]);
        }

        internal override void ExportPrivateSeeds(Span<byte> destination)
        {
            byte[] kemSeed = (_kemPrivateKey ?? throw new CryptographicException("An ML-KEM private key is required.")).GetSeed();
            try
            {
                kemSeed.CopyTo(destination[..KemSeedSize]);
                _signatureSeed.CopyTo(destination[KemSeedSize..]);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kemSeed);
            }
        }

        internal override void Encapsulate(out byte[] encapsulation, out byte[] secret)
        {
            MLKemEncapsulator encapsulator = new(KemParameters);
            encapsulator.Init(_kemPublicKey);
            encapsulation = new byte[encapsulator.EncapsulationLength];
            secret = new byte[encapsulator.SecretLength];
            encapsulator.Encapsulate(encapsulation, secret);
        }

        internal override byte[] Decapsulate(byte[] encapsulation)
        {
            MLKemDecapsulator decapsulator = new(KemParameters);
            decapsulator.Init(_kemPrivateKey ?? throw new CryptographicException("An ML-KEM private key is required."));
            byte[] secret = new byte[decapsulator.SecretLength];
            decapsulator.Decapsulate(encapsulation, secret);
            return secret;
        }

        internal override byte[] Sign(byte[] message)
        {
            MLDsaSigner signer = new(SignatureParameters, deterministic: false);
            signer.Init(forSigning: true, _signaturePrivateKey ?? throw new CryptographicException("An ML-DSA private key is required."));
            signer.BlockUpdate(message);
            return signer.GenerateSignature();
        }

        internal override bool Verify(byte[] message, ReadOnlySpan<byte> signature)
        {
            MLDsaSigner signer = new(SignatureParameters, deterministic: false);
            signer.Init(forSigning: false, _signaturePublicKey);
            signer.BlockUpdate(message);
            return signer.VerifySignature(signature.ToArray());
        }

        public override void Dispose()
        {
            _kemPrivateKey = null;
            _signaturePrivateKey = null;
            if (_signatureSeed is not null)
            {
                CryptographicOperations.ZeroMemory(_signatureSeed);
            }
        }
    }
}
