using System.Collections;
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class SyphonController : MonoBehaviour
{
    [Header("Клавиши управления")]
    public KeyCode actionKey = KeyCode.Keypad5;   
    public KeyCode crouchKey = KeyCode.Keypad2;   

    [Header("Настройки движения")]
    public float moveSpeed = 5f;
    public float rotateSpeed = 150f;
    public float gravity = -18f;
    public float climbSpeed = 2f;
    public float playerHeightStanding = 1.9f;

    [Header("Плавность приседа")]
    public float crouchChangeSpeed = 5f; 
    public float crouchMoveSpeed = 1.5f; 

    [Header("Ссылки")]
    public Transform visualModel; 
    private Animator anim;

    private CharacterController controller;
    private Vector3 velocity;
    private bool isClimbing = false, isCrouching = false, isHanging = false;
    private float currentWallTopY;
    private int climbableLayer;

    void Start() {
        controller = GetComponent<CharacterController>();
        climbableLayer = LayerMask.GetMask("Climbable");
        anim = GetComponentInChildren<Animator>();
        
        controller.height = playerHeightStanding;
        controller.center = new Vector3(0, playerHeightStanding / 2f, 0);
        
        transform.position += Vector3.up * 0.1f;
        Physics.SyncTransforms();
    }

    void Update() {
        // 1. ПЛАВНЫЙ РОСТ
        float targetHeight = isCrouching ? 1.0f : playerHeightStanding;
        float targetCenterY = isCrouching ? 0.5f : playerHeightStanding / 2f;

        controller.height = Mathf.MoveTowards(controller.height, targetHeight, crouchChangeSpeed * Time.deltaTime);
        controller.center = new Vector3(0, Mathf.MoveTowards(controller.center.y, targetCenterY, (crouchChangeSpeed / 2f) * Time.deltaTime), 0);

        AdjustVisual();

        if (isClimbing) return;

        // 2. ЛОГИКА СОСТОЯНИЙ
        if (isHanging) {
            HandleHangingInput();
        } else {
            if (Input.GetKeyDown(actionKey) && !isCrouching) {
                CheckForClimb();
            }

            if (controller.isGrounded) {
                HandleGroundMovement();
            } else {
                ApplyGravityOnly();
                if (anim) anim.SetFloat("Forward", 0, 0.1f, Time.deltaTime);
            }
        }

        // ОБНОВЛЕНИЕ ПАРАМЕТРОВ АНИМАТОРА
        if (anim != null) {
            anim.SetBool("isCrouching", isCrouching);
            anim.SetBool("isHanging", isHanging);
            anim.SetBool("isGrounded", controller.isGrounded);
        }
    }

    void HandleGroundMovement() {
        isCrouching = Input.GetKey(crouchKey);

        if (!controller.enabled) return;
        if (velocity.y < 0) velocity.y = -2f;

        float moveZ = Input.GetAxis("Vertical");
        float moveX = Input.GetAxis("Horizontal");

        if (anim != null) {
            anim.SetFloat("Forward", moveZ, 0.1f, Time.deltaTime);
            anim.SetFloat("Turn", moveX, 0.1f, Time.deltaTime);
        }

        float turnMod = Mathf.Abs(moveZ) > 0.1f ? 0.5f : 1.0f; 
        transform.Rotate(0, moveX * rotateSpeed * turnMod * Time.deltaTime, 0);

        float currentSpeed = isCrouching ? crouchMoveSpeed : moveSpeed;
        if (moveZ < -0.1f) currentSpeed *= 0.5f; 
        Vector3 moveDir = transform.forward * moveZ * currentSpeed;

        // СПУСК С КРАЯ
        if (!isClimbing && !isHanging && (moveZ < -0.1f || (isCrouching && moveZ > 0.1f))) {
            Vector3 checkDir = (moveZ > 0) ? transform.forward : -transform.forward;
            Vector3 rayOrigin = transform.position + Vector3.up * 0.5f + checkDir * 0.5f;
            RaycastHit edgeHit;
            if (!Physics.Raycast(rayOrigin, Vector3.down, 1.5f) && Physics.Raycast(rayOrigin + Vector3.down * 0.5f, -checkDir, out edgeHit, 1.2f, climbableLayer)) {
                currentWallTopY = edgeHit.collider.bounds.max.y;
                StartCoroutine(DropToHangRoutine(edgeHit));
                return;
            }
        }

        controller.Move(moveDir * Time.deltaTime);
        ApplyGravityOnly();
    }

    void ApplyGravityOnly() {
        if (controller == null || !controller.enabled) return;
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }

    void HandleHangingInput() {
        // Подтянуться (W)
        if (Input.GetKeyDown(KeyCode.W)) StartCoroutine(PullUpRoutine());
        
        // Спрыгнуть (S)
        if (Input.GetKeyDown(KeyCode.S)) { 
            isHanging = false; 
            isCrouching = false; 
            controller.enabled = true; 
            velocity = Vector3.zero; 
            if(anim) anim.SetBool("isHanging", false);
        }

        float side = Input.GetAxis("Horizontal");
        if (anim) anim.SetFloat("Turn", side, 0.1f, Time.deltaTime);

        if (Mathf.Abs(side) > 0.1f) {
            Vector3 sDir = transform.right * side * climbSpeed * Time.deltaTime;
            if (Physics.Raycast(transform.position + Vector3.up * 1.5f + sDir.normalized * 0.4f, transform.forward, 1f, climbableLayer)) 
                transform.position += sDir;
        }
    }

	void AdjustVisual() {
		if (visualModel != null) {
			// Раньше мы ставили модель в центр: controller.center.y
			// Теперь ставим её в НИЗ капсулы:
			// Низ капсулы это всегда (Центр - Половина высоты)
			float bottomY = controller.center.y - (controller.height / 2f);
			visualModel.localPosition = new Vector3(0, bottomY, 0);
			
			visualModel.localScale = Vector3.one; 
		}
	}

void CheckForClimb() {
    RaycastHit hit;
    Vector3 rayOrigin = transform.position + Vector3.up * 0.4f;
    if (Physics.Raycast(rayOrigin, transform.forward, out hit, 1.5f, climbableLayer)) {
        currentWallTopY = hit.collider.bounds.max.y;
        float diff = currentWallTopY - transform.position.y;
        
        if (diff >= 0.4f && diff < 2.0f) {
            StartCoroutine(VaultRoutine(hit));
        }
        else if (diff >= 2.0f && diff <= 4.0f) {
            // Включаем ТОЛЬКО вис. Никаких триггеров тут быть не должно!
            StartCoroutine(HangRoutine(hit)); 
        }
    }
}


    IEnumerator VaultRoutine(RaycastHit hit) {
        isClimbing = true; controller.enabled = false;
        transform.rotation = Quaternion.Euler(0, Quaternion.LookRotation(-hit.normal).eulerAngles.y, 0);
        
        // Анимация Vault обычно быстрая, можно добавить триггер если есть анимация
        Vector3 mPos = new Vector3(transform.position.x, currentWallTopY + 0.05f, transform.position.z);
        float t = 0; while (t < 0.3f) { transform.position = Vector3.Lerp(transform.position, mPos, t / 0.3f); t += Time.deltaTime; yield return null; }
        t = 0; while (t < 0.2f) { transform.position = Vector3.Lerp(transform.position, mPos + transform.forward * 1.0f, t / 0.2f); t += Time.deltaTime; yield return null; }

        controller.enabled = true; isClimbing = false; Physics.SyncTransforms();
    }

IEnumerator HangRoutine(RaycastHit hit) {
    isClimbing = true; 
    controller.enabled = false;
    transform.rotation = Quaternion.Euler(0, Quaternion.LookRotation(-hit.normal).eulerAngles.y, 0);
    
    // ОТСТУП ОТ СТЕНЫ: Увеличил до 0.75f, чтобы не входил в стену
    Vector3 hPos = new Vector3(transform.position.x, currentWallTopY - 2.3f, transform.position.z) + transform.forward * 0.75f;
    
    if(anim) anim.SetBool("isHanging", true);

    float t = 0; 
    while (t < 0.4f) { 
        transform.position = Vector3.Lerp(transform.position, hPos, t / 0.4f); 
        t += Time.deltaTime; yield return null; 
    }
    
    transform.position = hPos; isHanging = true; isClimbing = false;
}

    IEnumerator DropToHangRoutine(RaycastHit hit) {
        isClimbing = true; isCrouching = false; controller.enabled = false;
        transform.rotation = Quaternion.Euler(0, Quaternion.LookRotation(-hit.normal).eulerAngles.y, 0);
        
        if(anim) anim.SetBool("isHanging", true);

        Vector3 hPos = new Vector3(transform.position.x, currentWallTopY - 2.3f, transform.position.z) - transform.forward * 0.2f;
        float t = 0; while (t < 0.5f) { transform.position = Vector3.Lerp(transform.position, hPos, t / 0.5f); t += Time.deltaTime; yield return null; }
        
        isHanging = true; isClimbing = false;
    }

IEnumerator PullUpRoutine() {
    isClimbing = true; 
    isHanging = false;
    
    if(anim) {
        // 1. Сначала выключаем вис
        anim.SetBool("isHanging", false);
        // 2. Сбрасываем Forward в 0, чтобы он не "бежал" вверх
      //  anim.SetFloat("Forward", 0);
        // 3. Активируем триггер
        anim.SetTrigger("ClimbUpTrigger"); 
    }

    // --- ФАЗА 1: CLIMB START ---
    float startAnimDuration = 1.0f; // Подставь свою длину
    Vector3 sPos = transform.position;
    Vector3 midPos = new Vector3(sPos.x, currentWallTopY + 0.05f, sPos.z);
    
    float t = 0;
    while (t < startAnimDuration) { 
        transform.position = Vector3.Lerp(sPos, midPos, t / startAnimDuration); 
        t += Time.deltaTime; 
        yield return null; 
    }
    transform.position = midPos;

    // --- ФАЗА 2: CLIMB END ---
    float endAnimDuration = 1.5f; // Подставь свою длину
    Vector3 fPos = midPos + transform.forward * 0.8f; 

    t = 0;
    while (t < endAnimDuration) { 
        transform.position = Vector3.Lerp(midPos, fPos, t / endAnimDuration); 
        t += Time.deltaTime; 
        yield return null; 
    }

    // ФИНАЛ
    transform.position = fPos;
    Physics.SyncTransforms();
    controller.enabled = true; 
    velocity = Vector3.zero;
    isClimbing = false;
}








}
