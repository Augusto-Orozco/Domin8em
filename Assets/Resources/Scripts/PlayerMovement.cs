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
    public float moveSpeed = 80f;
    public float sprint = 2f;
    public float gravity = -20f;
    [Min(0f)] public float jumpForce = 8f;

    [Header("Cámara y mouse")]
    public Transform cameraTransform;
    public float mouseSensitivity = 15f;
    public float minPitch = -35f;
    public float maxPitch = 60f;
    [Min(0f)] public float cameraHeight = 1.6f;

    [Header("Arma")]
    public Vector3 weaponLocalPosition = new Vector3(0.25f, -0.2f, 0.5f);
    public Vector3 weaponLocalRotation;
    [Min(0.01f)] public float shotInterval = 0.12f;
    [Min(0.1f)] public float bulletSpeed = 80f;
    [Min(0.1f)] public float bulletLifetime = 5f;
    [Min(0f)] public float bulletDamage = 10f;
    public bool hidePlayerRenderersInFirstPerson = true;
    public AudioClip shootSound;
    [Range(0f, 1f)] public float shootVolume = 0.6f;

    [Header("Munición")]
    [Min(1)] public int magazineSize = 50;
    [Min(0)] public int startingMagazines = 3;
    [Min(0f)] public float reloadTime = 1.5f;
    public Key reloadKey = Key.R;

    [Header("Espectador")]
    [Min(0.1f)] public float spectatorSpeed = 20f;

    private CharacterController controller;
    private PlayerHealth playerHealth;
    private Vector3 verticalVelocity;
    private float cameraPitch;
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

    private float EyeHeight => controller.center.y - controller.height * 0.5f + cameraHeight;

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
        if (hidePlayerRenderersInFirstPerson)
        {
            foreach (Renderer playerRenderer in GetComponentsInChildren<Renderer>())
            {
                playerRenderer.enabled = false;
            }
        }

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
        bool hasControl = Cursor.lockState == CursorLockMode.Locked;
        HandleMouseLook();
        if (IsSpectating)
        {
            if (hasControl)
            {
                HandleSpectatorFlight();
            }

            return;
        }

        if (hasControl)
        {
            HandleMovement();
        }

        HandleGravity();

        if (hasControl && Keyboard.current != null && Keyboard.current[reloadKey].wasPressedThisFrame)
        {
            StartReload();
        }

        if (IsReloading && Time.time >= reloadEndTime)
        {
            IsReloading = false;
            SpareMagazines--;
            AmmoInMagazine = magazineSize;
            AmmoChanged?.Invoke(this);
        }

        if (hasControl && Mouse.current != null && Mouse.current.leftButton.isPressed)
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

        if (Cursor.lockState != CursorLockMode.Locked || Time.timeScale == 0f || !Application.isFocused)
        {
            ignoreMouseFrames = 2;
            return;
        }

        if (ignoreMouseFrames > 0)
        {
            ignoreMouseFrames--;
            return;
        }

        Vector2 mouseDelta = Vector2.ClampMagnitude(Mouse.current.delta.ReadValue() * mouseSensitivity * 0.02f, 45f);
        transform.Rotate(Vector3.up * mouseDelta.x);

        if (cameraTransform != null)
        {
            cameraPitch = Mathf.Clamp(cameraPitch - mouseDelta.y, IsSpectating ? -89f : minPitch, IsSpectating ? 89f : maxPitch);
            cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }
    }

    private static float Axis(Keyboard keyboard, Key negative, Key positive)
    {
        return (keyboard[positive].isPressed ? 1f : 0f) - (keyboard[negative].isPressed ? 1f : 0f);
    }

    private float SprintFactor(Keyboard keyboard)
    {
        return keyboard.leftShiftKey.isPressed ? Mathf.Max(1f, sprint) : 1f;
    }

    private void HandleMovement()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.spaceKey.isPressed && controller.isGrounded)
        {
            verticalVelocity.y = jumpForce;
        }

        Vector3 moveDirection = (transform.forward * Axis(keyboard, Key.S, Key.W) + transform.right * Axis(keyboard, Key.A, Key.D)).normalized;
        controller.Move(moveDirection * moveSpeed * SprintFactor(keyboard) * Time.deltaTime);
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
        Vector3 direction = view.forward * Axis(keyboard, Key.S, Key.W) +
                            view.right * Axis(keyboard, Key.A, Key.D) +
                            Vector3.up * Axis(keyboard, Key.LeftCtrl, Key.Space);
        float speed = spectatorSpeed * (keyboard.leftShiftKey.isPressed ? SprintFactor(keyboard) * 2f : 1f);
        transform.position += direction.normalized * speed * Time.deltaTime;
    }

    private GameObject CreateWeapon(Transform parent, Vector3 localPosition, Vector3 localEuler)
    {
        GameObject weaponPrefab = Resources.Load<GameObject>(WeaponResourcePath);
        if (weaponPrefab == null)
        {
            Debug.LogError("No se encontró el prefab 'Resources/" + WeaponResourcePath + "'.", this);
            return null;
        }

        GameObject weapon = Instantiate(weaponPrefab, parent, false);
        weapon.transform.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(localEuler));
        aimPlayer = weapon.GetComponentInChildren<AimPlayer>(true);
        return weapon;
    }

    private void EquipWeapon()
    {
        bulletPrefab = Resources.Load<GameObject>(BulletResourcePath);
        if (cameraTransform == null || bulletPrefab == null)
        {
            Debug.LogError("PlayerMovement necesita una cámara y el prefab 'Resources/" + BulletResourcePath + "'.", this);
            return;
        }

        weaponPivot = new GameObject("WeaponPivot").transform;
        weaponPivot.SetParent(cameraTransform, false);
        weaponPivot.SetLocalPositionAndRotation(weaponLocalPosition, Quaternion.Euler(weaponLocalRotation));

        GameObject weapon = CreateWeapon(weaponPivot, Vector3.zero, Vector3.zero);
        if (weapon == null)
        {
            return;
        }

        muzzle = Array.Find(weapon.GetComponentsInChildren<Transform>(true), child => child.name == "Muzzle");
        if (aimPlayer == null || muzzle == null)
        {
            Debug.LogError("El prefab M4 debe incluir AimPlayer y un objeto hijo llamado Muzzle.", weapon);
            Destroy(weapon);
            aimPlayer = null;
            return;
        }

        aimPlayer.SetWeaponActive(true);
    }

    public void EquipRemoteWeaponVisual()
    {
        if (controller == null)
        {
            controller = GetComponent<CharacterController>();
        }

        GameObject weapon = CreateWeapon(transform, new Vector3(0f, EyeHeight, 0f) + weaponLocalPosition, weaponLocalRotation);
        if (weapon == null)
        {
            return;
        }

        if (aimPlayer != null)
        {
            aimPlayer.SetWeaponActive(false);
            aimPlayer = null;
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
        cameraTransform.SetLocalPositionAndRotation(new Vector3(0f, EyeHeight, 0f), Quaternion.identity);
        cameraPitch = 0f;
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

    private void TryShoot()
    {
        if (IsReloading || aimPlayer == null || muzzle == null || Time.time < nextShotTime)
        {
            return;
        }

        if (AmmoInMagazine > 0)
        {
            AmmoInMagazine--;
            Vector3 direction = aimPlayer.GetAimDirection(muzzle);
            SpawnBullet(muzzle.position, direction);
            BulletFired?.Invoke(muzzle.position, direction);
            nextShotTime = Time.time + shotInterval;
            AmmoChanged?.Invoke(this);
        }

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

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    private static readonly System.Collections.Generic.Stack<Projectile> BulletPool = new System.Collections.Generic.Stack<Projectile>();

    private static void ReleaseBullet(Projectile bullet)
    {
        bullet.gameObject.SetActive(false);
        BulletPool.Push(bullet);
    }

    private Projectile GetBullet(Vector3 position, Quaternion rotation)
    {
        while (BulletPool.Count > 0)
        {
            Projectile pooled = BulletPool.Pop();
            if (pooled != null)
            {
                pooled.transform.SetPositionAndRotation(position, rotation);
                return pooled;
            }
        }

        GameObject bullet = Instantiate(bulletPrefab, position, rotation);
        Rigidbody body = GetOrAdd<Rigidbody>(bullet);
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        if (bullet.GetComponent<Collider>() == null)
        {
            bullet.AddComponent<SphereCollider>().radius = 0.15f;
        }

        return GetOrAdd<Projectile>(bullet);
    }

    private void SpawnBullet(Vector3 position, Vector3 direction)
    {
        Projectile bullet = GetBullet(position, Quaternion.LookRotation(direction));
        bullet.Initialize(bulletDamage, playerHealth != null ? playerHealth.PlayerIndex : -1, transform, bulletLifetime, ReleaseBullet);
        bullet.gameObject.SetActive(true);
        Rigidbody body = bullet.GetComponent<Rigidbody>();
        body.position = position;
        body.linearVelocity = direction.normalized * bulletSpeed;
        body.angularVelocity = Vector3.zero;
        PlayShootSound();
    }

    private AudioSource shootSource;

    private void PlayShootSound()
    {
        if (shootSound == null)
        {
            shootSound = Resources.Load<AudioClip>("Imports/u_scysdwddsp-stone-effect-254998");
        }

        if (shootSound == null)
        {
            return;
        }

        if (shootSource == null)
        {
            shootSource = gameObject.AddComponent<AudioSource>();
            shootSource.playOnAwake = false;
            shootSource.spatialBlend = 1f;
            shootSource.minDistance = 3f;
            shootSource.maxDistance = 60f;
        }

        shootSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
        shootSource.PlayOneShot(shootSound, shootVolume);
    }
}
