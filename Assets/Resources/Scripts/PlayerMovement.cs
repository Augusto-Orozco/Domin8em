using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    private const string WeaponResourcePath = "Prefabs/GunsPrefabs/M4";
    private const string BulletResourcePath = "Prefabs/GunsPrefabs/M4BulletV3";

    public static PlayerMovement Local { get; private set; }

    public static event Action<PlayerMovement> LocalReady;

    [Header("Movimiento")]
    public float moveSpeed = 50f;
    [Tooltip("Multiplicador de velocidad al mantener Shift izquierdo.")]
    public float sprint = 1.5f;
    public float ExternalSpeedMultiplier { get; set; } = 1f;
    public float gravity = -20f;
    [Min(0f)] public float jumpForce = 8f;
    public bool readInput = true;

    [Header("Cámara y mouse")]
    [Tooltip("Asigna la cámara o el pivote de cámara que pertenece al personaje.")]
    public Transform cameraTransform;
    public float mouseSensitivity = 15f;
    public float minPitch = -35f;
    public float maxPitch = 60f;
    [Tooltip("Altura de los ojos medida desde la base del CharacterController.")]
    [Min(0f)] public float cameraHeight = 1.6f;

    [Header("Arma (posición solo por código)")]
    [Tooltip("Posición del arma respecto a la cámara: X derecha, Y arriba, Z adelante.")]
    public Vector3 weaponLocalPosition = new Vector3(0.25f, -0.2f, 0.5f);
    [Tooltip("Rotación del arma respecto a la cámara (grados).")]
    public Vector3 weaponLocalRotation;
    [Min(0.01f)] public float shotInterval = 0.12f;
    [Min(0.1f)] public float bulletSpeed = 80f;
    [Min(0.1f)] public float bulletLifetime = 5f;
    [Tooltip("Daño de cada bala a jugadores y fichas de dominó.")]
    [Min(0f)] public float bulletDamage = 10f;
    public bool hidePlayerRenderersInFirstPerson = true;

    [Header("Munición")]
    [Min(1)] public int magazineSize = 50;
    [Tooltip("Cargadores de repuesto con los que empieza el jugador.")]
    [Min(0)] public int startingMagazines = 3;
    [Min(0f)] public float reloadTime = 1.5f;
    public Key reloadKey = Key.R;

    [Header("Espectador (al ser eliminado)")]
    [Min(0.1f)] public float spectatorSpeed = 20f;

    private CharacterController controller;
    private PlayerHealth playerHealth;
    private Vector3 verticalVelocity;
    private float cameraPitch;
    private bool hasBubbleGun;
    private bool shootingActive;
    private float nextShotTime;
    private float reloadEndTime;
    private Transform weaponPivot;
    private Transform muzzle;
    private AimPlayer aimPlayer;
    private GameObject bulletPrefab;
    private int ignoreMouseFrames = 2;

    public event Action<Vector3, Vector3> BulletFired;

    public event Action<PlayerMovement> AmmoChanged;

    public int AmmoInMagazine { get; private set; }
    public int SpareMagazines { get; private set; }
    public bool IsReloading { get; private set; }
    public bool IsSpectating { get; private set; }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        playerHealth = GetComponent<PlayerHealth>();
        AmmoInMagazine = magazineSize;
        SpareMagazines = startingMagazines;
    }

    private void Start()
    {
        Local = this;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        SetupFirstPersonCamera();
        HidePlayerRenderers();
        EquipWeapon();
        LocalReady?.Invoke(this);
        AmmoChanged?.Invoke(this);
    }

    private void OnDestroy()
    {
        if (Local == this)
        {
            Local = null;
        }
    }

    private void Update()
    {
        if (IsSpectating)
        {
            if (readInput)
            {
                HandleMouseLook();
                HandleSpectatorFlight();
            }

            return;
        }

        if (readInput)
        {
            HandleMouseLook();
            HandleMovement();
            HandleReloadInput();
        }

        HandleGravity();
        UpdateReload();

        if (readInput && Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            TryShoot();
        }

        if (shootingActive)
        {
            TryShoot();
        }
    }

    private void HandleMouseLook()
    {
        if (Mouse.current == null)
        {
            return;
        }

        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (!locked || Time.timeScale == 0f || !Application.isFocused)
        {
            ignoreMouseFrames = 2;
            return;
        }

        if (ignoreMouseFrames > 0)
        {
            ignoreMouseFrames--;
            return;
        }

        Vector2 mouseDelta = Mouse.current.delta.ReadValue() * mouseSensitivity * 0.02f;
        mouseDelta = Vector2.ClampMagnitude(mouseDelta, 45f);
        transform.Rotate(Vector3.up * mouseDelta.x);

        if (cameraTransform != null)
        {
            cameraPitch -= mouseDelta.y;
            float min = IsSpectating ? -89f : minPitch;
            float max = IsSpectating ? 89f : maxPitch;
            cameraPitch = Mathf.Clamp(cameraPitch, min, max);
            cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }
    }

    private void HandleMovement()
    {
        if (Keyboard.current == null)
        {
            return;
        }

        float forwardInput = 0f;
        float strafeInput = 0f;

        if (Keyboard.current.wKey.isPressed)
        {
            forwardInput += 1f;
        }

        if (Keyboard.current.sKey.isPressed)
        {
            forwardInput -= 1f;
        }

        if (Keyboard.current.aKey.isPressed)
        {
            strafeInput -= 1f;
        }

        if (Keyboard.current.dKey.isPressed)
        {
            strafeInput += 1f;
        }

        if (Keyboard.current.spaceKey.isPressed && controller.isGrounded)
        {
            verticalVelocity.y = jumpForce;
        }

        Vector3 moveDirection = (transform.forward * forwardInput + transform.right * strafeInput).normalized;
        float speedMultiplier = Keyboard.current.leftShiftKey.isPressed ? Mathf.Max(1f, sprint) : 1f;
        controller.Move(
            moveDirection * moveSpeed * speedMultiplier * ExternalSpeedMultiplier * Time.deltaTime
        );
    }

    private void HandleGravity()
    {
        if (controller.isGrounded && verticalVelocity.y < 0f)
        {
            verticalVelocity.y = -2f;
        }

        verticalVelocity.y += gravity * Time.deltaTime;
        controller.Move(verticalVelocity * Time.deltaTime);
    }

    public void EnterSpectatorMode()
    {
        if (IsSpectating)
        {
            return;
        }

        IsSpectating = true;
        shootingActive = false;
        IsReloading = false;
        controller.enabled = false;
        if (weaponPivot != null)
        {
            weaponPivot.gameObject.SetActive(false);
        }

        if (aimPlayer != null)
        {
            aimPlayer.SetWeaponActive(false);
        }

        AmmoChanged?.Invoke(this);
    }

    private void HandleSpectatorFlight()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        Transform view = cameraTransform != null ? cameraTransform : transform;
        Vector3 direction = Vector3.zero;
        if (keyboard.wKey.isPressed) direction += view.forward;
        if (keyboard.sKey.isPressed) direction -= view.forward;
        if (keyboard.dKey.isPressed) direction += view.right;
        if (keyboard.aKey.isPressed) direction -= view.right;
        if (keyboard.spaceKey.isPressed) direction += Vector3.up;
        if (keyboard.leftCtrlKey.isPressed) direction -= Vector3.up;

        float speed = spectatorSpeed * (keyboard.leftShiftKey.isPressed ? Mathf.Max(1f, sprint) * 2f : 1f);
        transform.position += direction.normalized * speed * Time.deltaTime;
    }

    private void EquipWeapon()
    {
        if (cameraTransform == null)
        {
            Debug.LogError("PlayerMovement no encontró una cámara para equipar el arma.", this);
            return;
        }

        GameObject weaponPrefab = Resources.Load<GameObject>(WeaponResourcePath);
        bulletPrefab = Resources.Load<GameObject>(BulletResourcePath);
        if (weaponPrefab == null || bulletPrefab == null)
        {
            Debug.LogError(
                $"No se encontraron los prefabs requeridos en Resources: '{WeaponResourcePath}' y '{BulletResourcePath}'.",
                this
            );
            return;
        }

        weaponPivot = new GameObject("WeaponPivot").transform;
        weaponPivot.SetParent(cameraTransform, false);
        weaponPivot.localPosition = weaponLocalPosition;
        weaponPivot.localRotation = Quaternion.Euler(weaponLocalRotation);

        GameObject weapon = Instantiate(weaponPrefab, weaponPivot, false);
        weapon.transform.localPosition = Vector3.zero;
        weapon.transform.localRotation = Quaternion.identity;

        aimPlayer = weapon.GetComponentInChildren<AimPlayer>(true);
        foreach (Transform child in weapon.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "Muzzle")
            {
                muzzle = child;
                break;
            }
        }

        if (aimPlayer == null || muzzle == null)
        {
            Debug.LogError("El prefab M4 debe incluir AimPlayer y un objeto hijo llamado Muzzle.", weapon);
            Destroy(weapon);
            return;
        }

        aimPlayer.SetWeaponActive(true);
        hasBubbleGun = true;
    }

    public void EquipRemoteWeaponVisual()
    {
        GameObject weaponPrefab = Resources.Load<GameObject>(WeaponResourcePath);
        if (weaponPrefab == null)
        {
            return;
        }

        CharacterController body = controller != null ? controller : GetComponent<CharacterController>();
        float eyes = body != null ? body.center.y - body.height * 0.5f + cameraHeight : cameraHeight;

        GameObject weapon = Instantiate(weaponPrefab, transform, false);
        weapon.transform.SetLocalPositionAndRotation(
            new Vector3(0f, eyes, 0f) + weaponLocalPosition,
            Quaternion.Euler(weaponLocalRotation));

        AimPlayer aim = weapon.GetComponentInChildren<AimPlayer>(true);
        if (aim != null)
        {
            aim.SetWeaponActive(false);
        }

        foreach (Collider weaponCollider in weapon.GetComponentsInChildren<Collider>(true))
        {
            weaponCollider.enabled = false;
        }
    }

    private void SetupFirstPersonCamera()
    {
        if (cameraTransform == null || cameraTransform == transform)
        {
            return;
        }

        cameraTransform.SetParent(transform, false);
        float heightFromControllerBottom = controller.center.y - controller.height * 0.5f + cameraHeight;
        cameraTransform.localPosition = new Vector3(0f, heightFromControllerBottom, 0f);
        cameraTransform.localRotation = Quaternion.identity;
        cameraPitch = 0f;
    }

    private void HidePlayerRenderers()
    {
        if (!hidePlayerRenderersInFirstPerson)
        {
            return;
        }

        foreach (Renderer playerRenderer in GetComponentsInChildren<Renderer>())
        {
            playerRenderer.enabled = false;
        }
    }

    public void EquipBubbleGun()
    {
        if (!hasBubbleGun)
        {
            EquipWeapon();
        }
    }

    public bool HasBubbleGun()
    {
        return hasBubbleGun;
    }

    public void StartShooting()
    {
        TryShoot();
    }

    public void SetShootingActive(bool active)
    {
        shootingActive = active;
        if (active)
        {
            TryShoot();
        }
    }

    private void HandleReloadInput()
    {
        if (Keyboard.current != null && Keyboard.current[reloadKey].wasPressedThisFrame)
        {
            StartReload();
        }
    }

    public bool StartReload()
    {
        if (IsReloading || IsSpectating || SpareMagazines <= 0 || AmmoInMagazine >= magazineSize)
        {
            return false;
        }

        IsReloading = true;
        reloadEndTime = Time.time + reloadTime;
        AmmoChanged?.Invoke(this);
        return true;
    }

    private void UpdateReload()
    {
        if (!IsReloading || Time.time < reloadEndTime)
        {
            return;
        }

        IsReloading = false;
        SpareMagazines--;
        AmmoInMagazine = magazineSize;
        AmmoChanged?.Invoke(this);
    }

    private void TryShoot()
    {
        if (!hasBubbleGun || IsSpectating || IsReloading || aimPlayer == null || muzzle == null || bulletPrefab == null ||
            Time.time < nextShotTime)
        {
            return;
        }

        if (AmmoInMagazine <= 0)
        {
            StartReload();
            return;
        }

        AmmoInMagazine--;
        Vector3 direction = aimPlayer.GetAimDirection(muzzle);
        SpawnBullet(muzzle.position, direction);
        BulletFired?.Invoke(muzzle.position, direction);
        nextShotTime = Time.time + Mathf.Max(0.01f, shotInterval);
        AmmoChanged?.Invoke(this);

        if (AmmoInMagazine <= 0)
        {
            StartReload();
        }
    }

    public void SpawnNetworkBullet(Vector3 position, Vector3 direction)
    {
        if (bulletPrefab == null)
        {
            bulletPrefab = Resources.Load<GameObject>(BulletResourcePath);
        }

        if (bulletPrefab != null && direction.sqrMagnitude > 0f)
        {
            SpawnBullet(position, direction);
        }
    }

    private Collider SpawnBullet(Vector3 position, Vector3 direction)
    {
        GameObject bullet = Instantiate(
            bulletPrefab,
            position,
            Quaternion.LookRotation(direction)
        );

        Rigidbody bulletBody = bullet.GetComponent<Rigidbody>();
        if (bulletBody == null)
        {
            bulletBody = bullet.AddComponent<Rigidbody>();
        }

        Collider bulletCollider = bullet.GetComponent<Collider>();
        if (bulletCollider == null)
        {
            SphereCollider sphereCollider = bullet.AddComponent<SphereCollider>();
            sphereCollider.radius = 0.15f;
            bulletCollider = sphereCollider;
        }

        bulletBody.useGravity = false;
        bulletBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        bulletBody.linearVelocity = direction.normalized * bulletSpeed;

        foreach (Collider playerCollider in GetComponentsInChildren<Collider>())
        {
            if (playerCollider != null)
            {
                Physics.IgnoreCollision(bulletCollider, playerCollider);
            }
        }

        Projectile projectile = bullet.GetComponent<Projectile>();
        if (projectile == null)
        {
            projectile = bullet.AddComponent<Projectile>();
        }

        projectile.Initialize(bulletDamage, playerHealth != null ? playerHealth.PlayerIndex : -1, transform);

        Destroy(bullet, bulletLifetime);
        return bulletCollider;
    }
}
