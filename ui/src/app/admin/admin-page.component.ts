import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { AgentApiService, StoredDocument } from '../agent-api.service';

/** One file in the upload list, with what happened to it. */
interface UploadItem {
  name: string;
  state: 'waiting' | 'uploading' | 'done' | 'skipped' | 'failed';
  note: string;
}

/**
 * The ADMIN's window: put the company's policy documents in, and take them out.
 * The agents can only answer from what is uploaded here.
 */
@Component({
  selector: 'app-admin-page',
  imports: [FormsModule],
  templateUrl: './admin-page.component.html',
  styleUrl: './admin-page.component.css'
})
export class AdminPageComponent implements OnInit {
  documents: StoredDocument[] = [];
  uploads: UploadItem[] = [];
  uploading = false;
  error = '';

  /** "Delete everything" only works after typing DELETE. */
  confirmText = '';
  deletingAll = false;

  constructor(private api: AgentApiService) {}

  ngOnInit(): void {
    this.load();
  }

  get totalChunks(): number {
    let total = 0;
    for (const document of this.documents) {
      total += document.chunks;
    }
    return total;
  }

  /** Files chosen in the file picker: upload them one by one (each one is embedded by Ollama). */
  onFilesChosen(event: Event): void {
    const input = event.target as HTMLInputElement;
    const files: File[] = [];

    if (input.files) {
      for (let i = 0; i < input.files.length; i++) {
        files.push(input.files[i]);
      }
    }

    input.value = ''; // so the same file can be chosen again later

    if (files.length === 0) {
      return;
    }

    this.uploads = [];
    for (const file of files) {
      this.uploads.push({ name: file.name, state: 'waiting', note: '' });
    }

    this.uploading = true;
    this.uploadNext(files, 0);
  }

  remove(document: StoredDocument): void {
    if (!confirm(`Remove "${document.fileName}"? The assistant will no longer use it.`)) {
      return;
    }

    this.api.deleteDocument(document.documentId).subscribe({
      next: () => this.load(),
      error: (error: HttpErrorResponse) => (this.error = `Could not remove it: ${error.message}`)
    });
  }

  deleteAll(): void {
    if (this.confirmText !== 'DELETE') {
      return;
    }

    this.deletingAll = true;

    this.api.deleteAllDocuments().subscribe({
      next: () => {
        this.deletingAll = false;
        this.confirmText = '';
        this.uploads = [];
        this.load();
      },
      error: (error: HttpErrorResponse) => {
        this.deletingAll = false;
        this.error = `Could not delete: ${error.message}`;
      }
    });
  }

  private uploadNext(files: File[], index: number): void {
    if (index >= files.length) {
      this.uploading = false;
      this.load();
      return;
    }

    const item = this.uploads[index];
    item.state = 'uploading';

    this.api.upload(files[index]).subscribe({
      next: result => {
        if (!result.storedInQdrant) {
          item.state = 'skipped';
          item.note = 'Already uploaded (same content).';
        } else {
          item.state = 'done';
          item.note = `${result.totalChunks} chunks`;
          if (result.previousVersionReplaced) {
            item.note += ', replaced the older version';
          }
        }
        this.uploadNext(files, index + 1);
      },
      error: (error: HttpErrorResponse) => {
        item.state = 'failed';
        item.note = typeof error.error === 'string' ? error.error : error.message;
        this.uploadNext(files, index + 1);
      }
    });
  }

  private load(): void {
    this.api.documents().subscribe({
      next: documents => {
        this.documents = documents;
        this.error = '';
      },
      error: () => (this.error = 'The API is not reachable. Is the .NET app running (and Qdrant)?')
    });
  }
}
