.. _refDPoP:

DPoP
====

`Demonstrating Proof of Possession (DPoP) <https://www.rfc-editor.org/rfc/rfc9449>`_
binds tokens to a public key held by the client. The client demonstrates
possession of the corresponding private key by signing a proof JWT for each
request.

Unlike a bearer token, a DPoP-bound token is intended to be used only with
a proof signed by the bound key. DPoP does not replace client authentication,
PKCE or TLS.

.. warning::
    DPoP token issuance alone does not protect an API. The API must validate
    the proof and its binding to the access token on every request.

    The built-in userinfo endpoint currently uses bearer-token validation
    and does not enforce DPoP proof binding.

Authorization code flow
^^^^^^^^^^^^^^^^^^^^^^^

A client using DPoP with an authorization code can:

#. Generate a key pair and keep the private key secure.
#. Bind the authorization code to the public key using one of these methods:
   * Send its JWK SHA-256 thumbprint as ``dpop_jkt`` in the
     :ref:`authorization request <refAuthorize>`.
   * Send ``dpop_jkt``, a ``DPoP`` proof header, or both to the
     :ref:`pushed authorization endpoint <refPushedAuthorization>`.
     If both are supplied, the thumbprint must match the proof's public key.
#. Redeem the authorization code at the token endpoint with a new proof
   signed by the same private key.
#. Send the resulting access token and a new DPoP proof to the API.

When a valid proof is supplied at the token endpoint, the response uses
``DPoP`` as its ``token_type``. The access token is bound to the proof's
public key through its ``cnf`` confirmation value.

DPoP can also be used with other token endpoint grant types. See the
:ref:`client configuration <refClient>` for the per-client requirement.

Proofs and nonces
^^^^^^^^^^^^^^^^^

A DPoP proof is a signed JWT supplied in the ``DPoP`` HTTP header. It
contains the public key, HTTP method, target URL, unique identifier and
issuance time. A server-issued nonce is also required in nonce-based
validation modes.

The ``htm`` claim must match the request method, including case. The
``htu`` claim identifies the external request URL without its query string
or fragment.

Create a new proof for every request. In particular, a proof for the PAR
endpoint cannot be reused at the token endpoint.

If the server returns ``use_dpop_nonce`` and a ``DPoP-Nonce`` response
header, retry the request with a new proof containing that nonce. The
client must also handle a new nonce challenge when a previous nonce expires.

Configuration
^^^^^^^^^^^^^

DPoP proof settings are configured through ``IdentityServerOptions``.
For example:

.. code-block:: csharp

    services.AddIdentityServer(options =>
    {
        options.DPoP.ProofTokenValidityDuration = TimeSpan.FromMinutes(1);
        options.DPoP.ServerClockSkew = TimeSpan.Zero;
    });

Require DPoP for an individual client:

.. code-block:: csharp

    var client = new Client
    {
        ClientId = "client1",
        RequireDPoP = true,
        DPoPClockSkew = TimeSpan.FromMinutes(5),
        DPoPValidationMode = DPoPTokenExpirationValidationMode.Iat
    };

The client must also be configured with the appropriate grant types, scopes
and authentication settings for its flow.

See :ref:`IdentityServer options <refOptions>` and :ref:`client
configuration <refClient>` for the available settings and defaults.

DPoP and mutual TLS
^^^^^^^^^^^^^^^^^^

Mutual TLS can authenticate a client while DPoP binds its access token.
When a valid DPoP proof is supplied, its confirmation value replaces any
existing confirmation value, including a certificate confirmation. The
resulting token is DPoP-bound, not certificate-bound. APIs must validate
the DPoP binding.

Calling an API
^^^^^^^^^^^^^^

The client presents a DPoP-bound access token using the ``DPoP``
authorization scheme and sends a separate proof for the API request:

.. code-block:: http

    GET /resource HTTP/1.1
    Host: api.example.com
    Authorization: DPoP <access-token>
    DPoP: <proof-jwt>

The API must validate the access token and the proof according to RFC 9449.
This includes checking the proof signature, request method and URL, freshness
and replay protection, the access token hash, and the proof key against the
token's ``cnf.jkt`` value. It must not accept a DPoP-bound token as an
ordinary bearer token.

For reference tokens, the API can obtain the confirmation value through
token introspection. API-side DPoP validation must be configured separately;
it is not enabled by issuing DPoP-bound tokens.

Refresh tokens
^^^^^^^^^^^^^^

When a refresh token is issued with a DPoP proof, this implementation
requires a proof when the refresh token is redeemed. If the client does
not require a client secret, the proof must use the original key.
Otherwise, it can use a different key. An unbound refresh token cannot
be upgraded to DPoP during redemption.

RFC 9449 binds public-client refresh tokens to the DPoP key, but describes
confidential-client refresh tokens as bound to the authenticated client
rather than the DPoP key.

Deployment
^^^^^^^^^^

In a multi-instance deployment, share the replay cache and ASP.NET Core data
protection keys between instances. Configure trusted reverse proxies so the
server sees the external request scheme, host and path, including any path
base. For path-based mutual TLS, the proof must use the external mTLS
endpoint path. See :ref:`DPoP deployment considerations <refDPoPDeployment>`.