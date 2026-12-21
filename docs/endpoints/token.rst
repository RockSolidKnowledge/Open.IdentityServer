Token Endpoint
==============

The token endpoint can be used to programmatically request tokens.
It supports the ``password``, ``authorization_code``, ``client_credentials``, ``refresh_token`` and ``urn:ietf:params:oauth:grant-type:device_code`` grant types.
Furthermore the token endpoint can be extended to support extension grant types.

.. Note:: Open.IdentityServer supports a subset of the OpenID Connect and OAuth 2.0 token request parameters. For a full list, see `here <http://openid.net/specs/openid-connect-core-1_0.html#TokenRequest>`_.

``client_id``
    client identifier (required – Either in the body or as part of the authorization header.)
``client_secret``
    client secret either in the post body, or as a basic authentication header. Optional.
``grant_type``
    ``authorization_code``, ``client_credentials``, ``password``, ``refresh_token``, ``urn:ietf:params:oauth:grant-type:device_code`` or custom
``scope``
    one or more registered scopes. If not specified, a token for all explicitly allowed scopes will be issued.
``redirect_uri`` 
    required for the ``authorization_code`` grant type
``code``
    the authorization code (required for ``authorization_code`` grant type)
``code_verifier``
    PKCE proof key
``username`` 
    resource owner username (required for ``password`` grant type)
``password``
    resource owner password (required for ``password`` grant type)
``acr_values``
   allows passing in additional authentication related information for the ``password`` grant type - Open.IdentityServer special cases the following proprietary acr_values:
``idp:name_of_idp`` 
    bypasses the login/home realm screen and forwards the user directly to the selected identity provider (if allowed per client configuration)
``tenant:name_of_tenant`` 
    can be used to pass a tenant name to the token endpoint
``refresh_token``
    the refresh token (required for ``refresh_token`` grant type)
``device_code``
    the device code (required for ``urn:ietf:params:oauth:grant-type:device_code`` grant type)
``resource``
    :ref:`resource indicator <refResourceIndicators>` for the token request. Must be a valid URI. If follwing an authorize request, must also be a resource originally granted in that authorize request.

DPoP
^^^^

A client can send a signed proof JWT in the ``DPoP`` HTTP request header.
The proof header contains ``typ`` set to ``dpop+jwt``, an allowed ``alg``,
and the public key in ``jwk``. The proof must contain ``jti``, ``htm``,
``htu`` and ``iat`` claims. The client's DPoP validation mode determines
whether the issuance time is checked and whether a nonce is required.
Use a new proof for each request.

If the authorization code is bound to a DPoP key, the proof must use that
key. A successful request with a valid proof returns ``token_type`` as
``DPoP`` and binds the access token to the proof's public key.

When a refresh token is issued with a DPoP proof, this implementation
requires a proof when the refresh token is redeemed. If the client does
not require a client secret, the proof must use the original key.
Otherwise, it can use a different key. An unbound refresh token cannot
be upgraded to DPoP during redemption.

RFC 9449 binds public-client refresh tokens to the DPoP key, but describes
confidential-client refresh tokens as bound to the authenticated client
rather than the DPoP key.

Invalid proofs return ``invalid_dpop_proof``. When a nonce is required,
the server can return ``use_dpop_nonce`` and a ``DPoP-Nonce`` response
header. Retry with a new proof containing the supplied nonce.

Example
^^^^^^^

.. code-block:: http

    POST /connect/token
    CONTENT-TYPE application/x-www-form-urlencoded

        client_id=client1&
        client_secret=secret&
        grant_type=authorization_code&
        code=hdh922&
        redirect_uri=https://myapp.com/callback

(Form-encoding removed and line breaks added for readability)