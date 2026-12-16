using System.Collections.Generic;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    // Prefab kunci: SpriteRenderer + Collider2D (Is Trigger).
    // RoomDoor mengisi field "door" otomatis saat kunci dimunculkan.
    public class KeyPickup : MonoBehaviour
    {
        public static readonly List<KeyPickup> All = new List<KeyPickup>();

        [HideInInspector] public RoomDoor door;

        [Header("Animasi melayang")]
        public float bobHeight = 0.15f;
        public float bobSpeed = 3f;

        private Vector3 startPos;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Start()
        {
            startPos = transform.position;
            var col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void Update()
        {
            transform.position = startPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.CompareTag("Player")) return;

            // Kunci hanya bisa diambil kalau RoomDoor sudah melepasnya (ruangan bersih)
            if (door == null || !door.KeyAvailable) return;

            door.CollectKey(gameObject); // kirim objek ini supaya pintu tahu kunci MANA yang diambil
            gameObject.SetActive(false); // bukan Destroy, supaya kunci di scene bisa dipakai lagi setelah reset
        }
    }
}