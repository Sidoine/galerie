import argparse
import io
import json
import logging
import os
import subprocess
import threading
import time
import unicodedata
from pathlib import Path
from urllib.parse import urlsplit

import requests
import torch
from PIL import Image, ImageOps
from transformers import AutoProcessor, Qwen3VLForConditionalGeneration


QWEN_MODEL = "Qwen/Qwen3-VL-4B-Instruct"
QWEN_REVISION = "ebb281ec70b05090aa6165b016eac8ec08e71b17"
DEFAULT_PIPELINE_VERSION = "qwen3-vl-fr-v1"
MAX_PREVIEW_BYTES = 16 * 1024 * 1024
POLL_SECONDS = 15
HEARTBEAT_SECONDS = 15
DEFAULT_GPU_LIMIT = 15
GPU_POLL_SECONDS = 5
GPU_SETTLE_SECONDS = 1.1
QWEN_MAX_TAGS = 3
QWEN_PROMPT = (
    "Donne de zéro à trois mots-clés courts en français pour retrouver cette photo. "
    "Commence par le sujet principal, puis ajoute seulement des éléments distinctifs clairement visibles. "
    "Écarte les termes génériques, les couleurs seules, les synonymes et les détails incertains. "
    "Associe une couleur à son sujet si elle aide à le reconnaître. "
    "N’invente aucun lieu, nom propre, lien familial, ni contenu caché. "
    'Réponds uniquement en JSON : {"tags":["mot-clé"]}. Si rien de distinctif n’est visible, renvoie {"tags":[]}.'
)
GENERIC_QWEN_TAGS = {
    "photo", "image", "personne", "personnes", "objet", "objets", "gens",
    "blanc", "blanche", "noir", "noire", "rouge", "bleu", "bleue", "vert", "verte",
    "jaune", "gris", "grise", "violet", "violette",
}


class RetryLater(Exception):
    pass


class InvalidTagResponse(Exception):
    pass


def parse_qwen_tags(response):
    response = response.strip()
    if response.startswith("```") and response.endswith("```"):
        response = response.partition("\n")[2][:-3].strip()
    try:
        payload = json.loads(response)
    except ValueError as error:
        raise InvalidTagResponse() from error
    labels = payload.get("tags") if isinstance(payload, dict) else None
    if not isinstance(labels, list) or not all(isinstance(label, str) for label in labels):
        raise InvalidTagResponse()

    tags = []
    seen = set()
    for label in labels:
        if any(unicodedata.category(char).startswith("C") for char in label):
            continue
        label = " ".join(unicodedata.normalize("NFC", label).lower().split()).strip(" .,;:!?")
        key = " ".join(label.replace("-", " ").split()).casefold()
        if not any(char.isalpha() for char in label) or len(label) > 64 or key in seen or key in GENERIC_QWEN_TAGS:
            continue
        seen.add(key)
        tags.append({"label": label, "score": None})
        if len(tags) == QWEN_MAX_TAGS:
            break
    return tags


class QwenTagger:
    def __init__(self):
        if not torch.cuda.is_available():
            raise RuntimeError("CUDA is unavailable. Install a CUDA build of PyTorch for this GPU.")
        self.device = torch.device("cuda")
        self.processor = AutoProcessor.from_pretrained(QWEN_MODEL, revision=QWEN_REVISION)
        self.model = Qwen3VLForConditionalGeneration.from_pretrained(
            QWEN_MODEL, revision=QWEN_REVISION, dtype=torch.bfloat16, attn_implementation="sdpa",
        ).to(self.device).eval()
        logging.info("Modèle Qwen chargé sur %s", torch.cuda.get_device_name(self.device))

    @torch.inference_mode()
    def tags(self, image):
        image.thumbnail((600, 600))
        messages = [{"role": "user", "content": [
            {"type": "image", "image": image},
            {"type": "text", "text": QWEN_PROMPT},
        ]}]
        batch = self.processor.apply_chat_template(
            messages, tokenize=True, add_generation_prompt=True,
            return_dict=True, return_tensors="pt",
        ).to(self.device)
        output = self.model.generate(
            **batch, do_sample=False, max_new_tokens=96, pad_token_id=self.processor.tokenizer.eos_token_id,
        )
        response = self.processor.decode(output[0, batch.input_ids.shape[1]:], skip_special_tokens=True)
        return parse_qwen_tags(response)


class Agent:
    def __init__(self, server, token, pipeline_version, tagger=None, *, gpu_limit=DEFAULT_GPU_LIMIT):
        self.url = f"{server.rstrip('/')}/api/tagging/agent"
        self.pipeline_version = pipeline_version
        self.tagger = tagger
        self.gpu_limit = gpu_limit
        self.gpu_uuid = f"GPU-{torch.cuda.get_device_properties().uuid}"
        self.gpu_paused = False
        self.session = requests.Session()
        self.session.headers["Authorization"] = f"Bearer {token}"

    def gpu_is_idle(self):
        try:
            response = subprocess.run(
                ["nvidia-smi", "-i", self.gpu_uuid, "--query-gpu=utilization.gpu",
                 "--format=csv,noheader,nounits"],
                check=True, capture_output=True, text=True, timeout=5,
                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
            )
            utilization = int(response.stdout.strip())
        except (OSError, ValueError, subprocess.SubprocessError):
            utilization = None

        if utilization is not None and 0 <= utilization <= self.gpu_limit:
            return True

        if not self.gpu_paused:
            detail = "mesure indisponible" if utilization is None else f"charge GPU {utilization} %"
            logging.info("Tagging en pause (%s)", detail)
        self.gpu_paused = True
        self.unload_model()
        return False

    def wait_for_idle_gpu(self):
        while True:
            if self.gpu_is_idle():
                if not self.gpu_paused:
                    return
                time.sleep(GPU_POLL_SECONDS)
                if self.gpu_is_idle():
                    self.gpu_paused = False
                    logging.info("GPU disponible, reprise du tagging")
                    return
            time.sleep(GPU_POLL_SECONDS)

    def unload_model(self):
        if self.tagger is not None:
            self.tagger = None
            torch.cuda.empty_cache()

    def release(self, path):
        with self.request("POST", f"{path}/release", allowed=(409,)):
            pass

    def request(self, method, path, *, payload=None, stream=False, allowed=()):
        try:
            response = self.session.request(
                method, f"{self.url}/{path}", json=payload,
                timeout=(5, 40), stream=stream, allow_redirects=False,
            )
        except requests.RequestException as error:
            raise RetryLater(type(error).__name__) from error

        status = response.status_code
        if 200 <= status < 300 or status in allowed:
            return response
        response.close()
        if status == 429 or status >= 500:
            raise RetryLater(f"HTTP {status}")
        if status == 409 and path == "claim":
            raise RuntimeError("The server pipeline version does not match GALERIE_TAGGING_PIPELINE.")
        raise RuntimeError(f"Unexpected server response HTTP {status} for {method}.")

    def fail(self, path, job_id, reason):
        with self.request("POST", f"{path}/fail", payload={"error": reason}, allowed=(409,)):
            logging.warning("Tâche %s — %s", job_id, reason)

    def process(self, job):
        path = f"jobs/{job['id']}/{job['leaseId']}"
        try:
            with self.request("GET", f"{path}/preview", stream=True, allowed=(404, 409, 500)) as response:
                if response.status_code == 409:
                    return
                if response.status_code == 404:
                    self.fail(path, job["id"], "Aperçu introuvable")
                    return
                if response.status_code == 500:
                    self.fail(path, job["id"], "Erreur de génération de l’aperçu")
                    return
                data = io.BytesIO()
                for chunk in response.iter_content(chunk_size=65536):
                    data.write(chunk)
                    if data.tell() > MAX_PREVIEW_BYTES:
                        self.fail(path, job["id"], "Aperçu supérieur à 16 Mio")
                        return
        except requests.RequestException as error:
            raise RetryLater(type(error).__name__) from error

        try:
            data.seek(0)
            with Image.open(data) as image:
                preview = ImageOps.exif_transpose(image).convert("RGB")
        except (OSError, ValueError, Image.DecompressionBombError):
            self.fail(path, job["id"], "Aperçu illisible")
            return

        try:
            with preview:
                if not self.gpu_is_idle():
                    self.release(path)
                    return
                if self.tagger is None:
                    self.tagger = QwenTagger()
                    time.sleep(GPU_SETTLE_SECONDS)
                    if not self.gpu_is_idle():
                        self.release(path)
                        return
                tags = self.tagger.tags(preview)
        except InvalidTagResponse:
            self.fail(path, job["id"], "Réponse du modèle illisible")
            return
        except torch.cuda.OutOfMemoryError:
            logging.warning("Mémoire vidéo insuffisante, tâche remise en file")
        else:
            with self.request("POST", f"{path}/complete", payload={"tags": tags}, allowed=(409,)) as response:
                if response.status_code != 409:
                    logging.info("Tâche %s — %s tags enregistrés", job["id"], len(tags))
            return

        self.gpu_paused = True
        self.unload_model()
        self.release(path)
        time.sleep(POLL_SECONDS)

    def run(self):
        stopped = threading.Event()
        heartbeat = threading.Thread(target=self.send_heartbeats, args=(stopped,), daemon=True)
        heartbeat.start()
        try:
            self.process_queue()
        finally:
            stopped.set()

    def send_heartbeats(self, stopped):
        previous_error = None
        with requests.Session() as session:
            session.headers["Authorization"] = self.session.headers["Authorization"]
            payload = {"pipelineVersion": self.pipeline_version}
            while not stopped.is_set():
                try:
                    with session.post(f"{self.url}/heartbeat", json=payload, timeout=(5, 5),
                                      allow_redirects=False) as response:
                        error = None if response.status_code == 204 else f"HTTP {response.status_code}"
                except requests.RequestException as exception:
                    error = type(exception).__name__
                if error and error != previous_error:
                    logging.warning("Signal de présence non transmis (%s)", error)
                previous_error = error
                stopped.wait(HEARTBEAT_SECONDS)

    def process_queue(self):
        delay = POLL_SECONDS
        while True:
            try:
                self.wait_for_idle_gpu()
                payload = {"pipelineVersion": self.pipeline_version, "count": 1}
                with self.request("POST", "claim", payload=payload) as response:
                    jobs = response.json()
                if jobs:
                    self.process(jobs[0])
                    time.sleep(GPU_SETTLE_SECONDS)
                else:
                    self.unload_model()
                    time.sleep(POLL_SECONDS)
                delay = POLL_SECONDS
            except RetryLater as error:
                logging.warning("Galerie indisponible (%s). Nouvelle tentative dans %s s.", error, delay)
                self.unload_model()
                time.sleep(delay)
                delay = min(delay * 2, 120)


def main():
    parser = argparse.ArgumentParser(description="Agent GPU de tagging pour Galerie.")
    parser.add_argument("--image", type=Path, help="Évalue une photo locale sans appeler Galerie.")
    parser.add_argument("--max-gpu-load", type=int, default=DEFAULT_GPU_LIMIT,
                        help="Charge GPU maximale hors inférence, en %% (15 par défaut).")
    args = parser.parse_args()
    if not 0 <= args.max_gpu_load < 100:
        parser.error("--max-gpu-load doit être compris entre 0 et 99.")

    pipeline_version = os.environ.get("GALERIE_TAGGING_PIPELINE") or DEFAULT_PIPELINE_VERSION
    if args.image is None:
        if pipeline_version.casefold().startswith("siglip2-"):
            parser.error(f"Cette version de pipeline a été retirée. Utilisez {DEFAULT_PIPELINE_VERSION} sur le serveur et l’agent.")
        server = os.environ.get("GALERIE_TAGGING_URL", "")
        token = os.environ.get("GALERIE_TAGGING_TOKEN", "")
        url = urlsplit(server)
        loopback = url.hostname in ("localhost", "127.0.0.1", "::1")
        if (not url.hostname or url.username or url.password or url.query or url.fragment or
                (url.scheme != "https" and not (loopback and url.scheme == "http")) or not token):
            parser.error("Configurez GALERIE_TAGGING_URL en HTTPS et GALERIE_TAGGING_TOKEN.")

    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if args.image:
        tagger = QwenTagger()
        with Image.open(args.image) as image:
            tags = tagger.tags(ImageOps.exif_transpose(image).convert("RGB"))
        print(json.dumps(tags, ensure_ascii=False, indent=2))
        return

    Agent(server, token, pipeline_version, gpu_limit=args.max_gpu_load).run()


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        logging.info("Agent arrêté.")
