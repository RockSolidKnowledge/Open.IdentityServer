.. _refMlDsa:
Post-Quantum Signing with ML-DSA
================================

Open.IdentityServer can sign tokens with ML-DSA, the lattice-based signature algorithm standardized in FIPS 204.
`RFC 9964 <https://www.rfc-editor.org/rfc/rfc9964.html>`_ registers it for JOSE under three parameter sets:

=============  ==========================  ==========  ==========  =========================
``alg``        NIST category (FIPS 204)    Public key  Signature   Signature, base64url
=============  ==========================  ==========  ==========  =========================
``ML-DSA-44``  2                           1,312 B     2,420 B     3,227 characters
``ML-DSA-65``  3                           1,952 B     3,309 B     4,412 characters
``ML-DSA-87``  5                           2,592 B     4,627 B     6,170 characters
=============  ==========================  ==========  ==========  =========================

For comparison, an RS256 signature with a 2048-bit key is 256 bytes, or 342 characters.
If you are unsure which parameter set to use, ML-DSA-65 is a reasonable middle ground.

Microsoft.IdentityModel defines these names as ``SecurityAlgorithms.MlDsa44``, ``MlDsa65`` and ``MlDsa87``; the examples below use them.

ML-DSA is opt-in. Existing RSA and ECDSA keys keep working, and each client and API resource chooses whether its tokens are signed with ML-DSA.

Platform requirements
^^^^^^^^^^^^^^^^^^^^^
.NET does not implement ML-DSA itself; it uses the operating system's cryptography library.
Check ``MLDsa.IsSupported`` at runtime.

=====================================================================================  ==============
Platform                                                                               ML-DSA
=====================================================================================  ==============
Linux with OpenSSL 3.5 or later (e.g. Alpine 3.22+, Ubuntu 26.04, Debian 13)           Supported
Linux with OpenSSL older than 3.5 (e.g. Ubuntu 24.04, Debian 12, Azure Linux 3.0)      Not supported
Windows Server 2025, Windows 11 24H2 and later, with the November 2025 updates         Supported
Windows Server 2022 and earlier                                                        Not supported
macOS                                                                                  Not supported
=====================================================================================  ==============

.. Note:: The default .NET 10 container images are based on Ubuntu 24.04 and ship OpenSSL 3.0, so ``MLDsa.IsSupported`` is ``false`` in them.
    The ``-alpine`` images and the ``-resolute`` images (Ubuntu 26.04) ship OpenSSL 3.5.

The same requirements apply to every .NET client and API that has to verify an ML-DSA token. Other stacks have requirements of their own.

Signing with ML-DSA
^^^^^^^^^^^^^^^^^^^
Register an ML-DSA signing key in addition to your existing key::

    var mlDsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);
    var key = new MlDsaSecurityKey(mlDsa) { KeyId = "ml-dsa-2026-12" };

    builder.Services.AddIdentityServer()
        .AddSigningCredential(rsaCertificate)          // stays the default
        .AddSigningCredential(key, SecurityAlgorithms.MlDsa65);

In a real deployment, load the key from secure storage rather than generating it at startup.
The smallest form to store is the 32-byte seed: ``ExportMLDsaPrivateSeed`` writes it and ``MLDsa.ImportMLDsaPrivateSeed`` restores the key from it, given the parameter set, so store that next to the seed.
The PKCS#8 methods (``ExportPkcs8PrivateKey``, ``ImportPkcs8PrivateKey``) and the APIs that create and read certificates with an ML-DSA key are still marked experimental in .NET 10.
Using them raises ``SYSLIB5006``, which is a compile error until you suppress it.

A certificate with an ML-DSA key is registered like an RSA certificate, but name the algorithm, because the default is RS256:
``AddSigningCredential(certificate, SecurityAlgorithms.MlDsa65)``, or ``AddValidationKey(certificate, SecurityAlgorithms.MlDsa65)`` for a key that is only published.
An ``AKP`` ``JsonWebKey`` that holds the private key can be registered as a signing credential as well; it must name its parameter set in ``alg``, as RFC 9964 requires.
Other key types, such as a custom key backed by a cloud KMS or an HSM, are refused for ML-DSA algorithms, because their parameter set cannot be checked.
The :ref:`compatibility key stores <refCompatibility>` only read keys that Duende IdentityServer created, and Duende never creates ML-DSA keys, so register them as shown above.

.. Warning:: The first signing key you register is the default for every client and API resource that does not name an algorithm.
    Register your RSA or ECDSA key first, unless you want everything to switch to ML-DSA at once.
    Back-channel logout tokens are always signed with the default key, whatever algorithms a client allows.

The key parameter set must match the algorithm: an ``ML-DSA-44`` key cannot sign as ``ML-DSA-65``, and registering it that way with ``AddSigningCredential`` fails at startup.
The JWKS always publishes an ML-DSA key under its own parameter set.
An ``AKP`` ``JsonWebKey`` registered only for validation is not checked at startup: if its ``pub`` is missing, cannot be decoded, or does not have the size of its ML-DSA ``alg``, the JWKS request fails and no key is served until it is fixed. The exception and the log name the key.

Choosing ML-DSA per client and API resource
^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
Identity tokens follow the client's ``AllowedIdentityTokenSigningAlgorithms``::

    new Client
    {
        ClientId = "web",
        AllowedGrantTypes = GrantTypes.Code,
        AllowedIdentityTokenSigningAlgorithms = { SecurityAlgorithms.MlDsa65 },
        // ...
    }

Access tokens follow the API resource's ``AllowedAccessTokenSigningAlgorithms``, so an API moves to ML-DSA independently of the clients that call it::

    new ApiResource("invoices")
    {
        AllowedAccessTokenSigningAlgorithms = { SecurityAlgorithms.MlDsa65 }
    }

If a single access token covers several API resources, the resources that name algorithms must share at least one, or issuing the token fails.
A resource that names no algorithm accepts whatever the others chose, so it receives an ML-DSA token when another resource in the same request requires one.

Discovery
^^^^^^^^^
The JWKS publishes an ML-DSA key as an ``AKP`` key, with the raw public key in ``pub``::

    {
      "kty": "AKP",
      "use": "sig",
      "kid": "ml-dsa-2026-12",
      "alg": "ML-DSA-65",
      "pub": "nbXs9Xf2...(2,603 characters)"
    }

Each ML-DSA key without a certificate adds between 1.8 and 3.5 KB to the JWKS. A key with a certificate is also published with ``x5c``, which adds roughly another 7 KB for ML-DSA-65.
The algorithm also appears in ``id_token_signing_alg_values_supported``.

Hash claims and front-channel flows
^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
OpenID Connect computes ``at_hash`` and ``c_hash``, and FAPI computes ``s_hash``, with the hash function named by the token's ``alg``, for example SHA-256 for RS256.
Neither OpenID Connect nor RFC 9964 defines a hash for ML-DSA, so identity tokens signed with ML-DSA carry none of these claims until a specification, such as a recommendation from the OpenID Foundation, defines one.

This is fine for the authorization code flow, where the client receives the identity token directly from the token endpoint and ``at_hash`` is optional.
In the implicit and hybrid flows, three response types require these claims: ``id_token token`` needs ``at_hash``, and ``code id_token`` and ``code id_token token`` need ``c_hash``.
So identity tokens for these response types are never signed with ML-DSA:

* A client that may request one of these response types cannot list an ML-DSA algorithm in ``AllowedIdentityTokenSigningAlgorithms``:
  a client that allows the hybrid grant type, or the implicit grant type with ``AllowAccessTokensViaBrowser``.
  Open.IdentityServer reports such a client as invalid when it validates the client configuration.
  With the client stores registered through ``AddInMemoryClients`` or ``AddClientStore``, which validate each client they load, requests from such a client are then treated as coming from an unknown client.
* A client that lists no algorithm gets your default signing key. If that key is ML-DSA, a request for one of these three response types
  is refused before anything is stored: the user sees the error page with ``server_error``, and Open.IdentityServer does not redirect to the client.
  So while implicit or hybrid clients rely on the default key, keep an RSA or ECDSA key as the default,
  or list only RSA or ECDSA algorithms in those clients' ``AllowedIdentityTokenSigningAlgorithms``.

``response_type=id_token`` needs none of these claims, so it is signed with the client's key as usual (the default key when the client lists no algorithm), ML-DSA included. Requests without an identity token (``token``, ``code token``) are not affected.

Client compatibility
^^^^^^^^^^^^^^^^^^^^
Before you publish an ML-DSA key in production, check every client and API that reads your JWKS.

* **Unknown keys.** Some JWT libraries reject the whole key set when they meet a key type they do not know, which breaks sign-in for everyone the moment an ``AKP`` key appears.
  Microsoft.IdentityModel ignores keys it cannot use (checked with versions 6.36, 7.7, 8.0, 8.19, 8.22 and 8.23), so .NET clients keep validating RS256 tokens.
* **Verifying ML-DSA.** A client or API needs a library that implements RFC 9964 and, for .NET, a platform that supports ML-DSA.
  For .NET that is Microsoft.IdentityModel 8.23 or later (see its `changelog <https://github.com/AzureAD/azure-activedirectory-identitymodel-extensions-for-dotnet/blob/dev/CHANGELOG.md>`_): 8.19 added ML-DSA, but before 8.23 ``JsonWebKeySet.GetSigningKeys()`` drops ``AKP`` keys, so a token cannot be validated against a JWKS.
  For other stacks, the OpenID Foundation keeps a `list of library support <https://openid.net/post-quantum-openid-connect/>`_.
* **Restricting algorithms.** While you still publish RSA or ECDSA keys, a client that accepts any published algorithm is only as strong as the weakest one.
  Once a client or API has moved, it should accept ML-DSA only, for example with ``TokenValidationParameters.ValidAlgorithms`` in .NET.

Token size
^^^^^^^^^^
Moving a token from RS256 to ML-DSA adds about 2.9 KB (ML-DSA-44), 4.1 KB (ML-DSA-65) or 5.8 KB (ML-DSA-87). Check every place a token travels:

* **Authorization headers.** Servers and proxies limit header size, for example nginx at 8 KB per header line by default (``large_client_header_buffers``) and Kestrel at 32 KB for all request headers.
  An ML-DSA-87 access token with a modest payload comes close to the nginx limit.
* **Cookies.** Browsers limit a cookie to about 4 KB. ASP.NET Core splits large authentication cookies into chunks, but storing tokens in the cookie (``SaveTokens``) adds every stored token to it,
  and all chunks still travel in one ``Cookie`` header, which counts against the proxy's header limit. Consider a server-side ticket store.
* **URLs.** The authorization code flow returns tokens over the back channel. For tokens in front-channel responses, use ``form_post`` rather than a URL fragment or query string.
  Clients also send identity tokens back as ``id_token_hint``, to the end session endpoint and to the authorize endpoint (for example with ``prompt=none``).
  In a query string, any ML-DSA identity token exceeds the default 2,048-byte query string limit of IIS request filtering, and an ML-DSA-87 token comes close to the 8 KB request line limit of Kestrel (``MaxRequestLineSize``).
  Send these requests as a form POST, which both endpoints accept, or raise those limits.
* **Logs and storage.** Anything that stores or logs tokens, such as reference token stores or request logs, grows by the same amount.

Measured with .NET 10 and OpenSSL 3.5 on a single machine, signing with ML-DSA-44 took about as long as with RSA-2048, and ML-DSA-65 and ML-DSA-87 about twice as long.
Verifying took roughly ten times as long as with RSA-2048, which verifies unusually fast, but both stayed well under a millisecond per token.

Scope
^^^^^
This page covers tokens Open.IdentityServer issues. Verifying ML-DSA signatures on incoming JWTs, such as client assertions (``private_key_jwt``) and request objects, is not covered.
